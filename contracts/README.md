# Pogodba za presojo tveganja

`horica.risk.v1.RiskAssessmentService/EvaluateRisk` je unarni gRPC klic. [Pogodba Protobuf](risk-assessment.proto)

| Vhod | Pomen |
| --- | --- |
| `claim_id`, `analysis_round` | ID zahtevka do 128 znakov in pozitivna številka kroga analize iz Claims. |
| `amount` | Pozitiven `int64` v celih centih EUR. Znesek 300 EUR je `30000`, 300,01 EUR pa `30001`. Risk znesek primerja v centih brez dodatnega zaokroževanja. |
| `policy` | Potrjeni veljavnost (`policy_valid`) in kritje (`covered`) na datum škode iz PolicyService. |
| `evidence` | Prisotnost, popolnost in preverjenost zahtevanih dokazil za isti `analysis_round`. |

Manjkajoče dejstvo pomeni neznan izid. Izrecni `false` pomeni, da pogoj ni izpolnjen. `optional` ohrani to razliko posamezno za vsako polje. Izpuščena celotna skupina ostane izpuščena tudi v odgovoru. [Prisotnost polj v Protobuf](https://protobuf.dev/programming-guides/field_presence/)

Neveljaven ID, nepozitiven krog, manjkajoč ali nepozitiven znesek ter valuta zunaj trenutno podprtega `EUR` vrnejo gRPC status `INVALID_ARGUMENT`. Veljaven vhod po uspešnem zapisu v PostgreSQL vrne `OK`, oceno, stabilne kode razlogov z opisi, prejeta dejstva, `rules_version` in predlog obravnave. Odločitev o zahtevku ostane v Claims.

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
| Agent | Posreduje razpoložljiva dejstva o dokazilih. Pythonov odjemalec preveri natančno oceno in skladnost predloga. Agent veljaven `MANUAL_REVIEW` preslika v `REVIEW` z razlogi in izračunano oceno. Pri tehnični napaki pripravi `REVIEW` s kodo napake in brez ocene. |
| Claims | Odločitev temelji na dogovorjenem dogodku priporočila. Pred priklopom je treba uskladiti prenos kritja, preverjenosti dokazil in verzije pravil ter obravnavo manjkajočih vrednosti. |

## Servisni dostop in odjemalec

RiskService sprejme klic `EvaluateRisk` prek TLS z glavo `Authorization: Bearer <servisni žeton>`. Na strežniku nastavi `RiskAccess__AgentToken`, pri Agentu pa zagotovi isto vrednost iz nastavitev okolja. Za to povezavo uporabi namenski naključno ustvarjeni žeton. Ločena okolja imajo ločene žetone. Manjkajoč ali napačen žeton in klic brez TLS vrnejo `UNAUTHENTICATED`. TLS mora segati do RiskService. [Avtentikacija gRPC](https://grpc.io/docs/guides/auth/) · [gRPC v ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/grpc/aspnetcore?view=aspnetcore-10.0)

[Pythonov odjemalec](../clients/python/risk_client.py) ob vsakem klicu nastavi rok, privzeto 2 sekundi, in izvede en poskus. Kanal ponovno uporabi za več zahtev. Konstruktor sprejme drugačen pozitiven `timeout_seconds` in po potrebi javno potrdilo zaupanja vredne lokalne CA. [Roki gRPC](https://grpc.io/docs/guides/deadlines/)

| Težava | `RiskReviewRequired.code` |
| --- | --- |
| Iztekel se je rok klica. | `RISK_TIMEOUT` |
| Ciljni RiskService je nedosegljiv. | `RISK_UNAVAILABLE` |
| Servisni dostop je zavrnjen. | `RISK_ACCESS_DENIED` |
| Strežnik je zavrnil zahtevo. | `RISK_REQUEST_REJECTED` |
| Odziv nima uporabne ali skladne ocene, razlogov ali predloga. | `RISK_INVALID_RESPONSE` |
| Druga napaka gRPC. | `RISK_CALL_FAILED` |

Pri `RiskReviewRequired` Agent posreduje `REVIEW` s kodo napake in `riskScore: null`. Če ponovni klic za isti zahtevek odpove, pri tem priporočilu počisti tudi morebitno prejšnjo oceno. Pri veljavnem odzivu prenesi vsak razlog kot niz `CODE: opis`. Claims obdrži končno odločitev.

## Shramba ocen v PostgreSQL

RiskService uporablja svojo logično bazo PostgreSQL. Pred zagonom nastavi `ConnectionStrings__RiskDb` s povezavo do te baze. Iz korena repozitorija uporabi začetno migracijo z orodjem `dotnet-ef` 10.0.15. Začetna migracija pripravi prazno tabelo. V okolju za namestitev migracijo izvedi kot ločen korak. [Namestitev migracij EF Core](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/applying)

```powershell
dotnet ef database update --project .\src\RiskService\RiskService.csproj
```

Tabela `risk_assessments` hrani ID zahtevka, krog, uporabljeno različico pravil, upoštevana dejstva in znesek, oceno v stotinkah, `auto_eligible`, urejene razloge in čas prvega zapisa. Uporabljena različica pripada vsaki posamezni oceni. Pri spremembi vedenja pravil spremeni oznako različice.

Ponovljeni ali sočasni klici z enakim zahtevkom, krogom, različico in vhodnimi dejstvi uporabijo isti zapis. Spremenjena dejstva, nov krog ali nova različica ustvarijo nov zapis. Izpuščena dejstva se ohranijo ločeno od `false`. Pri napaki hrambe `EvaluateRisk` vrne `UNAVAILABLE`, odjemalec pa zahteva ročni pregled brez ocene. [Obravnava konflikta pri zapisu PostgreSQL](https://www.postgresql.org/docs/17/sql-insert.html#SQL-ON-CONFLICT)

Po lokalnem klicu lahko v `psql` razrešiš, katera pravila so ocenila vzorčni zahtevek.

```sql
SELECT analysis_round, rules_version, score_hundredths, auto_eligible, reasons, evaluated_at
FROM risk_assessments
WHERE claim_id = 'RISK-LOCAL-001'
ORDER BY analysis_round, evaluated_at, id;
```

## Lokalni primer

Ukaze izvedi v PowerShellu 7.2 ali novejšem iz korena repozitorija. V prvem terminalu nastavi `ConnectionStrings__RiskDb` in uporabi migracijo. Nato izvozi javni del lokalnega razvojnega potrdila v začasno mapo in zaženi RiskService z .NET 10. Vnesi namenski lokalni servisni žeton. [Razvojna potrdila .NET](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-dev-certs)

```powershell
$riskLocal = Join-Path ([System.IO.Path]::GetTempPath()) 'horica-risk-local'
New-Item -ItemType Directory -Force -Path $riskLocal | Out-Null
dotnet dev-certs https --export-path "$riskLocal\localhost.pem" --format PEM
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:RiskAccess__AgentToken = Read-Host -MaskInput 'Lokalni servisni žeton Agenta'
dotnet run --project .\src\RiskService\RiskService.csproj --no-launch-profile -- --urls https://localhost:7262
```

V drugem terminalu pripravi Python 3.10 ali novejši in generiraj odjemalski datoteki iz iste pogodbe. Navodilo ustvari okolje in generirane datoteke v začasni mapi. [Generiranje odjemalca gRPC za Python](https://grpc.io/docs/languages/python/quickstart/)

```powershell
$riskLocal = Join-Path ([System.IO.Path]::GetTempPath()) 'horica-risk-local'
python -m venv "$riskLocal\venv"
$riskPython = Join-Path $riskLocal 'venv\Scripts\python.exe'
& $riskPython -m pip install -r .\clients\python\requirements.txt
$generated = (New-Item -ItemType Directory -Force -Path "$riskLocal\generated").FullName
& $riskPython -m grpc_tools.protoc -I .\contracts "--python_out=$generated" "--grpc_python_out=$generated" .\contracts\risk-assessment.proto
$env:PYTHONPATH = (Resolve-Path .\clients\python).Path + [System.IO.Path]::PathSeparator + $generated
$env:RISK_AGENT_TOKEN = Read-Host -MaskInput 'Isti lokalni servisni žeton'
$env:RISK_TEST_CA = Join-Path $riskLocal 'localhost.pem'
```

V istem terminalu pošlji vzorčni zahtevek s popolnimi in še nepreverjenimi dokazili.

```powershell
@'
import os
from pathlib import Path
from google.protobuf.json_format import MessageToJson
import risk_assessment_pb2 as contract
from risk_client import RiskGrpcClient, RiskReviewRequired

client = RiskGrpcClient(
    "localhost:7262",
    os.environ["RISK_AGENT_TOKEN"],
    root_certificates=Path(os.environ["RISK_TEST_CA"]).read_bytes(),
)
try:
    request = contract.EvaluateRiskRequest(
        claim_id="RISK-LOCAL-001",
        analysis_round=1,
        amount=contract.ClaimAmount(amount_minor_units=12000, currency_code="EUR"),
        policy=contract.PolicyFacts(policy_valid=True, covered=True),
        evidence=contract.EvidenceFacts(
            evidence_present=True, documents_complete=True, evidence_verified=False
        ),
    )
    print(MessageToJson(client.evaluate(request)))
except RiskReviewRequired as error:
    print("REVIEW", error.code)
finally:
    client.close()
'@ | & $riskPython -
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
