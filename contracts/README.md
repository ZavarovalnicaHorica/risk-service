# Pogodba za presojo tveganja

`horica.risk.v1.RiskAssessmentService/EvaluateRisk` je unarni gRPC klic. [Pogodba Protobuf](risk-assessment.proto)

| Vhod | Pomen |
| --- | --- |
| `claim_id`, `analysis_round` | ID zahtevka in pozitivna številka kroga analize iz Claims. |
| `amount` | Prisoten pozitiven znesek v najmanjši enoti valute. Trenutna izvedba sprejme `EUR` in cente. |
| `policy` | Potrjeni veljavnost (`policy_valid`) in kritje (`covered`) na datum škode iz PolicyService. |
| `evidence` | Prisotnost, popolnost in preverjenost dokazil. Vsak podatek je samostojen. |

Manjkajoče dejstvo pomeni neznan izid. Izrecni `false` pomeni, da pogoj ni izpolnjen. `optional` ohrani to razliko posamezno za vsako polje. Izpuščena celotna skupina ostane izpuščena tudi v odgovoru R1. [Prisotnost polj v Protobuf](https://protobuf.dev/programming-guides/field_presence/)

Prazen ID, nepozitiven krog, manjkajoč ali nepozitiven znesek ter valuta zunaj trenutno podprtega `EUR` vrnejo gRPC status `INVALID_ARGUMENT`. Veljaven vhod v R1 vrne `OK`, razlog `ASSESSMENT_NOT_AVAILABLE` in izrecni `auto_eligible: false`. Prejeta dejstva o polici in dokazilih vrne v isti obliki. Pri izračunani presoji pogodba predvideva oceno od 0 do 1 in `rules_version`. V R1 sta obe polji izpuščeni. Odločitev o zahtevku ostane v Claims.

## Predlog preslikave za Agent in Claims

| Vir | Preslikava |
| --- | --- |
| Claims | ID in `analysisRound` iz dogodka določita zahtevek in krog. Znani znesek v EUR se pretvori v cente ob pripravi zahteve. |
| PolicyService | `policyValid` in `covered` iz uspešne presoje na datum škode se preneseta v `policy.policy_valid` in `policy.covered`. Ob nedosegljivem viru dejstvi ostaneta neznani. |
| Agent | Posreduje dejstva o dokazilih, ki jih ima. Pri preslikavi odziva uporabi `score` le, kadar je polje prisotno. Trenutni simulirani model zahteva oceno, zato adapter ob odsotni oceni posreduje razlog za ročni pregled brez številčnega rezultata. |
| Claims | Odločitev temelji na dogovorjenem dogodku priporočila. Pred priklopom je treba uskladiti prenos kritja, preverjenosti dokazil in verzije pravil ter obravnavo manjkajočih vrednosti. |

## Lokalni primer

Iz korena repozitorija zaženi RiskService z .NET 10. Primer uporablja HTTP/2 na lokalnem naslovu. [gRPC v ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/grpc/aspnetcore?view=aspnetcore-10.0)

```powershell
dotnet run --project .\src\RiskService\RiskService.csproj --no-launch-profile -- --urls http://127.0.0.1:5129 --Kestrel:EndpointDefaults:Protocols=Http2
```

V drugem terminalu iz korena repozitorija pokliči gRPC s `grpcurl`. Povezavo vzpostavi s pomočjo iste pogodbe `.proto`. [Namestitev in uporaba grpcurl](https://github.com/fullstorydev/grpcurl#usage)

```powershell
@'
{
  "claimId": "RISK-LOCAL-001",
  "analysisRound": 1,
  "amount": {"amountMinorUnits": "12000", "currencyCode": "EUR"},
  "policy": {"policyValid": true, "covered": true},
  "evidence": {"evidencePresent": true, "documentsComplete": true, "evidenceVerified": false}
}
'@ | grpcurl -plaintext -import-path contracts -proto risk-assessment.proto -d '@' 127.0.0.1:5129 horica.risk.v1.RiskAssessmentService/EvaluateRisk
```

Pričakovani odgovor R1.

```json
{
  "reasons": [{"code": "ASSESSMENT_NOT_AVAILABLE", "description": "Risk scoring is not available."}],
  "policy": {"policyValid": true, "covered": true},
  "evidence": {"evidencePresent": true, "documentsComplete": true, "evidenceVerified": false},
  "autoEligible": false
}
```
