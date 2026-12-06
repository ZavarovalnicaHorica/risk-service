# Pogodba za presojo tveganja

`horica.risk.v1.RiskAssessmentService/EvaluateRisk` je unarni gRPC klic. [Pogodba Protobuf](risk-assessment.proto)

| Vhod | Pomen |
| --- | --- |
| `claim_id`, `analysis_round` | ID zahtevka in pozitivna številka kroga analize iz Claims. |
| `amount` | Pozitiven `int64` v celih centih EUR. Znesek 300 EUR je `30000`, 300,01 EUR pa `30001`. Risk znesek primerja v centih brez dodatnega zaokroževanja. |
| `policy` | Potrjeni veljavnost (`policy_valid`) in kritje (`covered`) na datum škode iz PolicyService. |
| `evidence` | Prisotnost, popolnost in preverjenost zahtevanih dokazil za isti `analysis_round`. |

Manjkajoče dejstvo pomeni neznan izid. Izrecni `false` pomeni, da pogoj ni izpolnjen. `optional` ohrani to razliko posamezno za vsako polje. Izpuščena celotna skupina ostane izpuščena tudi v odgovoru. [Prisotnost polj v Protobuf](https://protobuf.dev/programming-guides/field_presence/)

Prazen ID, nepozitiven krog, manjkajoč ali nepozitiven znesek ter valuta zunaj trenutno podprtega `EUR` vrnejo gRPC status `INVALID_ARGUMENT`. Veljaven vhod vrne `OK`, oceno, stabilne kode razlogov z opisi, prejeta dejstva, `rules_version` in predlog obravnave. Odločitev o zahtevku ostane v Claims.

## Dokazila

| Dejstvo | Kaj potrdi vrednost `true` |
| --- | --- |
| `evidence_present` | Na voljo je vsaj eno od zahtevanih dokazil. |
| `documents_complete` | Na voljo so vsa zahtevana dokazila. |
| `evidence_verified` | Vsa zahtevana dokazila so preverjena za isti krog analize. |

Risk presodi prejete trditve in jih vrne v odzivu. Manjkajoča predpostavka ostane neznana tudi, ko je poznejši pogoj potrjen. Izrecno nasprotje vrne še `EVIDENCE_FACTS_INCONSISTENT`. To velja, če je komplet označen kot popoln ali preverjen ob izrecno odsotnih dokazilih ali če je označen kot preverjen ob izrecno nepopolnih dokazilih. Vse te kombinacije vodijo v predlog ročnega pregleda.

## Presoja

Izračun se začne s 5 točkami. Točke se prištejejo po spodnjem vrstnem redu, vsota pa se omeji na razpon od 0 do 100.

| Pravilo | Dodatne točke | Razlogi |
| --- | ---: | --- |
| Veljavnost ali kritje na dan škode manjka oziroma je `false`. | 55 enkrat za polico | `POLICY_VALIDITY_UNKNOWN` ali `POLICY_INVALID`. `POLICY_COVERAGE_UNKNOWN` ali `POLICY_NOT_COVERED`. |
| Znesek preseže 300 EUR. | 25 | `AMOUNT_ABOVE_LIMIT`. |
| Prisotnost ali popolnost dokazil manjka oziroma je `false`. | 30 enkrat za dokazila | `EVIDENCE_PRESENCE_UNKNOWN` ali `EVIDENCE_MISSING`. `EVIDENCE_COMPLETENESS_UNKNOWN` ali `DOCUMENTS_INCOMPLETE`. |
| Dokazila so prisotna in popolna, preverjenost pa manjka ali je `false`. | 15 | `EVIDENCE_VERIFICATION_UNKNOWN` ali `EVIDENCE_NOT_VERIFIED`. |

Odziv zabeleži vsako manjkajoče ali negativno dejstvo. Tudi pri nepopolnih dokazilih navede izid preverjenosti, kazen za dokazila pa se obračuna po enem pravilu. Polje `score_hundredths` je natančna celoštevilska ocena v stotinkah. Polje `score` podaja isto oceno v razponu od 0 do 1. Na primer `score_hundredths: 20` pomeni `score: 0.20`. Primerjava s pragom uporablja cele stotinke.

`RISK_RECOMMENDATION_AUTO_ELIGIBLE` in `auto_eligible: true` zahtevata vse izrecne potrditve, znesek največ 300 EUR in oceno največ 20 stotink. Tak primer vrne `ALL_CHECKS_PASSED` in oceno 5 stotink. Pri manjkajočem, negativnem ali protislovnem pogoju odziv vsebuje `RISK_RECOMMENDATION_MANUAL_REVIEW` in `auto_eligible: false`. Popolna, a nepreverjena dokazila tako dajo 20 stotink in predlog ročnega pregleda.

`risk-v1` označuje prvo formulo R2. `risk-v2` označuje ista pravila točkovanja skupaj s preverjanjem skladnosti dokazil, natančno oceno v stotinkah in tipiziranim predlogom obravnave. Polji `score_hundredths` in `recommendation` sta dodani v obstoječo pogodbo gRPC v1.

## Predlog preslikave za Agent in Claims

| Vir | Preslikava |
| --- | --- |
| Claims | ID in `analysisRound` iz dogodka določita zahtevek in krog. Adapter pretvori že normalizirani znesek iz Claims v cele cente. |
| PolicyService | `policyValid` in `covered` iz uspešne presoje na datum škode se preneseta v `policy.policy_valid` in `policy.covered`. Ob nedosegljivem viru dejstvi ostaneta neznani. |
| Agent | Posreduje razpoložljiva dejstva o dokazilih. Prihodnji adapter uporabi natančno oceno in predlog obravnave. Pri `MANUAL_REVIEW`, nedoločenem predlogu ali odsotni natančni oceni posreduje primer v pregled skupaj z razlogi. |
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

Pričakovani odgovor za popolna in še nepreverjena dokazila.

```json
{
  "score": 0.20,
  "reasons": [{"code": "EVIDENCE_NOT_VERIFIED", "description": "Evidence has not been verified."}],
  "policy": {"policyValid": true, "covered": true},
  "evidence": {"evidencePresent": true, "documentsComplete": true, "evidenceVerified": false},
  "rulesVersion": "risk-v2",
  "autoEligible": false,
  "scoreHundredths": 20,
  "recommendation": "RISK_RECOMMENDATION_MANUAL_REVIEW"
}
```

Če v isti zahtevi nastaviš `evidenceVerified` na `true`, dobiš `scoreHundredths: 5`, `ALL_CHECKS_PASSED` in `RISK_RECOMMENDATION_AUTO_ELIGIBLE`.
