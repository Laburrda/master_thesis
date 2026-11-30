# Kontekst: projekt „Drop” – skalowanie sklepu pod nagły ruch (wersja 2, 2026-11-30)

> Projekt na przedmiot „Techniki tworzenia skalowalnych aplikacji webowych”. Realizowany samodzielnie.

**Status (2026-11-30):** prowadzący dał całkowicie wolną rękę; jedyny warunek: „coś ciekawego i konkretnego”. Formalnych wymagań brak. „Drop” to wiodąca propozycja, NIE ostateczny zakres: zakres doprecyzujemy w osobnym czacie na podstawie przykładowego zakresu przedmiotu (tematy, które prowadzący omawia). Start prac: po ukończeniu modułu 8 magisterki. Termin: luty lub „w trakcie”, do uzgodnienia.
 Ten plik jest nadrzędny dla projektu; pliki magisterki (`kontekst_projektu_api_i_decyzje.md`, `DB_KONTEKST.md`, `kontekst_sesji_modul_*.md`) opisują punkt wyjścia, ale ich zakazy (np. „nie optymalizuj”) tu NIE obowiązują. Oznaczenia: [USTALONE], [DOMYŚLNE], [OTWARTE].

## 0. Relacja z magisterką [USTALONE]

- **Osobne repozytorium**: kopia repozytorium magisterki z tagu `course-base` (po module 8a: wariant synchroniczny kompletny + rozdzielone Api, UUIDv5, poprawka `ON CONFLICT`, Dockerfile; bez RabbitMQ). Kopia z historią: `git clone` z tagu, nowy `origin`. Projekty `Shop.Api.Common` + `Shop.Api.Sync` są tu po prostu „API”. Od tej chwili kody żyją osobno; poprawki błędów we wspólnym kodzie przenoszę ręcznie, świadomie.
- Magisterka ma pierwszeństwo czasowe. Etapy oznaczone jako „bonus” można porzucić bez szkody dla projektu.
- Prowadzący wie, że API i baza pochodzą z pracy magisterskiej; wkładem projektu jest warstwa skalowania i eksperymenty.
- W magisterce zostaje: 1 instancja API, bez LB, bez Redisa, baza jedynym źródłem prawdy. Wszystko, co niżej, dotyczy tylko tego repozytorium.
- Synergia (robione raz, używane w obu): Dockerfile API, compose, skrypty k6, GitHub Actions, skrypty weryfikacji bazy. Etap K1 jest jednocześnie pilotażem harnessu magisterki.

## 1. Cel i scenariusz

**Scenariusz:** drop w stylu Black Week dużej sieci odzieżowej. O zapowiedzianej godzinie na sklep spada nagły ruch: dużo przeglądania katalogu i tysiące prób zakupu kilku gorących produktów o małym stanie.

**Cel:** zbudować i zmierzyć infrastrukturę, która:
- skaluje odczyty poziomo (wiele instancji API, cache),
- chroni bazę przed zalewem zapisów,
- rozkłada sprzedaż w czasie (nie „wszystko zniknęło w pierwszej sekundzie”, decyduje kolejność),
- reaguje na skok ruchu (skalowanie zaplanowane i reaktywne),
- nigdy nie sprzedaje ponad stan (niezmiennik z magisterki nadal obowiązuje i jest weryfikowany).

## 2. Tryb pracy [USTALONE]

Jak w magisterce (plik sesji, sekcja „Rola i sposób pracy”):
- **Mechanika** (Dockerfile, compose, YAML CI, konfiguracja, boilerplate IaC przy pierwszym podejściu): gotowy kod lub specyfikacja „plik → zmiana”.
- **Sedno** (dekorator cache, bramka „wyprzedane”, poczekalnia, logika autoskalera, polityki skalowania, IaC od drugiego podejścia): piszę sam; przykład na innej domenie, specyfikacja, kryterium „zrobione”, 1–2 pytania, przegląd z błędami i wyjaśnieniem.
- **Decyzje:** konsekwencje opcji, rekomendacja, decyzja moja.
- Po polsku, kod/komentarze/commity po angielsku. Fakty o wersjach i usługach (zwłaszcza AWS: ceny, kredyty, dostępność usług) weryfikować w dokumentacji.
- Pierwszy kontakt z większością tych narzędzi (Redis, reverse proxy produkcyjne, CI/CD, AWS, IaC), więc przy każdym nowym narzędziu najpierw krótka teoria i „dlaczego”.

## 3. Punkt wyjścia

- Solution .NET 10 (Clean Architecture): Api, Domain, Application, Infrastructure, IntegrationTests. Endpointy: `GET /products`, `GET /products/{id}`, `POST /orders`, `GET /orders/{id}`; idempotencja (`Idempotency-Key`), atomowy warunkowy `UPDATE`, test 100 równoległych zakupów bez nadsprzedaży.
- PostgreSQL 17 w compose, seed 2000 produktów (gorące id 1..100, stan 100), `verify_db.sh` z niezmiennikami.
- Ćwiczenie `ex2` (przedmiot): własny LB z DNS discovery, model otwarty generatora, load shedding, wnioski o zombie requests. Wiedza i wnioski do przeniesienia; własnego LB nie używamy produkcyjnie.
- `IProductReader` to gotowy szew na implementację z cache.

## 4. Architektura docelowa [DOMYŚLNE]

```
Lokalnie (docker compose, limity CPU per kontener):
k6 (host) → reverse proxy → API × N
                              ├─ Redis: cache katalogu, bramka "wyprzedane", poczekalnia
                              └─ PgBouncer → PostgreSQL

AWS (bonus):
k6 (EC2, ten sam region) → ALB → API × N (ECS Fargate; skalowanie zaplanowane + target tracking)
                                   ├─ Redis (ElastiCache lub kontener)
                                   └─ RDS Proxy → RDS PostgreSQL (jeden zapisujący)
CI/CD: GitHub Actions → obrazy (GHCR/ECR) → wdrożenie; infrastruktura jako kod, destroy po każdej sesji
```

## 5. Hipotezy (eksperymenty)

1. **H1:** odczyty z cache skalują się prawie liniowo z liczbą instancji API (do granicy sprzętu).
2. **H2:** zakupy gorącego produktu NIE skalują się z liczbą instancji (blokada wiersza); więcej instancji bez poolera pogarsza wynik (wyczerpanie połączeń).
3. **H3:** poczekalnia i bramka „wyprzedane” utrzymują p99 i obciążenie bazy w ryzach mimo skoku ruchu, bez naruszenia niezmiennika.
4. **H4:** autoskalowanie reaktywne spóźnia się na nagły drop; skalowanie zaplanowane przed zapowiedzianą godziną nie.

Pomiar: przepustowość, p50/p95/p99, odsetek błędów, liczba instancji w czasie, połączenia do bazy, poprawność (`verify_db.sh`). Generator w modelu otwartym (k6 `arrival-rate`), wnioski z `ex2`.

## 6. Etapy

| Moduł | Zakres | Zrobione, gdy | Status |
|---|---|---|---|
| K0 | Kopia repo, Dockerfile API, compose: Postgres + API × N + reverse proxy, `http` only | `docker compose up --scale api=3`, ruch rozkłada się na instancje, testy integracyjne zielone | minimum |
| K1 | k6: scenariusz katalogu i dropu; pomiar bazowy bez cache, limity CPU per kontener | wykresy przepustowość/p99 vs liczba instancji dla odczytu i zakupu | minimum |
| K2 | CI: GitHub Actions (build, testy z Postgresem jako kontener usługi, build obrazu) | zielony pipeline na push/PR | minimum |
| K3 | Redis: cache-aside katalogu (dekorator `IProductReader`), TTL/aktualizacja `stockAvailable` | H1 zmierzona; zgodność cache z bazą sprawdzona | minimum |
| K4 | Ochrona zapisu: mała pula per instancja, PgBouncer, bramka „wyprzedane” w Redisie | H2 zmierzona przed/po; niezmiennik OK | minimum |
| K5 | Poczekalnia (admission control, tempo R/s w konfiguracji) | H3 zmierzona; sprzedaż rozłożona w czasie | rozszerzenie |
| K6 | Autoskalowanie lokalne: prosty autoskaler (.NET + Docker API) albo od razu K7 | instancje przybywają pod ruchem i znikają po nim | rozszerzenie |
| K7 | AWS: IaC, ECR, ECS Fargate, ALB, RDS (+ Proxy), Redis, k6 na EC2; skalowanie zaplanowane vs reaktywne | H4 zmierzona; `destroy` zostawia zero zasobów | bonus |
| K8 | „Regiony”: routing po nagłówku/IP do pul instancji + sztuczne opóźnienie (`tc netem`/Toxiproxy) | widoczny koszt odległości od bazy | bonus |
| K9 | Raport i demo | raport z hipotezami, wykresami, wnioskami i ograniczeniami | minimum |

Frontend: tylko jeśli prowadzący zażąda (minimalny React/Vite: lista, szczegóły, „kup”).

## 7. Harmonogram (obok magisterki) [DOMYŚLNE]

| Okres | Magisterka (priorytet) | Projekt |
|---|---|---|
| grudzień | moduł 8 (8a: rozdzielenie Api, UUIDv5, Dockerfile; 8b: wariant zdarzeniowy) | ustalenie zakresu w osobnym czacie, propozycja do prowadzącego |
| przełom grudnia/stycznia | testy funkcjonalne wariantu zdarzeniowego | K0–K2 |
| styczeń | dalsze prace fazy 4 | K3–K5 |
| luty | harness i pilotaż | K6/K7 (bonus), K9 |

Termin oddania: luty lub „w trakcie” do uzgodnienia. Jeśli zabraknie czasu, wypada K8, potem K7, potem K6; minimum (K0–K4 + K9) jest pełnym projektem.

## 8. Decyzje

- [USTALONE] Osobne repozytorium, kopia z tagu `course-base`.
- [OTWARTE] Ostateczny zakres i nazwa projektu: do ustalenia w pierwszym czacie projektu (przykładowy zakres przedmiotu vs propozycja „Drop”).
- [USTALONE] Niezmiennik poprawności i `verify_db.sh` obowiązują w każdym etapie.
- [DOMYŚLNE] Reverse proxy lokalnie: narzędzie produkcyjne, nie własny LB z `ex2`. Kandydaci: nginx, YARP, Traefik (sam wykrywa kontenery). Decyzja w K0.
- [DOMYŚLNE] Cache-aside dla katalogu (to nie jest pełny CQRS); aktualizacja `stockAvailable` po zakupie jako krok w stronę CQRS.
- [DOMYŚLNE] Baza nadal źródłem prawdy o stanie. Rezerwacja w Redisie (`DECR`) i podział stanu na kubełki tylko jako ewentualne porównanie w rozszerzeniu.
- [OTWARTE] IaC: Terraform czy AWS CDK (C#). Decyzja przed K7.
- [OTWARTE] Redis w AWS: ElastiCache czy kontener na Fargate (koszt vs „managed”).
- [OTWARTE] Autoskaler lokalny (K6) czy od razu AWS.

## 9. Notatki techniczne (wnioski z rozmowy 2026-11-28)

- **Więcej połączeń ≠ więcej zakupów.** Postgres osiąga maksimum przy liczbie aktywnych połączeń rzędu liczby rdzeni; reszta się przepycha. N instancji × pula Npgsql (domyślnie zdaje się 100, zweryfikować) szybko przekracza `max_connections=200`. Rozwiązanie: mała pula per instancja + pooler (PgBouncer / RDS Proxy).
- **Bazę zabijają próby po wyprzedaniu**, nie sama sprzedaż (100 sztuk schodzi w ułamku sekundy). Bramka „wyprzedane” w Redisie jest bezpieczna, bo stan tylko maleje: nieaktualna kopia może zawyżać, nigdy zaniżać. Jeśli Redis mówi 0, w bazie jest 0. (Przestaje być prawdą, gdy dojdą zwroty/dostawy.)
- **Poczekalnia** rozwiązuje jednocześnie „wygładzenie” sprzedaży i ochronę bazy: tempo wpuszczania R dobierane do zmierzonej wydajności zapisu.
- **Autoskalowanie reaguje z opóźnieniem** (metryki, start zadań); przy zapowiedzianym dropie skaluje się z wyprzedzeniem, reaktywne to siatka bezpieczeństwa.
- **Multi-region z jednym globalnym stanem** to najtrudniejszy problem tematu (zapis i tak trafia do jednego regionu) – tylko symulacja w K8.
- **Lokalnie** wiele instancji dzieli te same rdzenie (i k6 też), więc skalowanie pokazuje się przez limity CPU per kontener, jak semafor w `ex2`.
- **W chmurze generator też w chmurze**, w tym samym regionie; k6 z laptopa przez domowe łącze mierzy łącze.
- **AWS (stan na 2026-11, zweryfikować przed K7):** nowe konto: 100 USD kredytów od razu + do 100 USD za korzystanie z usług; plan darmowy wygasa po 6 miesiącach lub po wyczerpaniu kredytów. Konto zakładać dopiero przed K7. Sprawdzić, czy ECS/ALB/RDS są dostępne na planie darmowym. Alert budżetowy i `destroy` po każdej sesji.

## 10. Sprzęt

HP Victus 16, Intel i5 (sprawdzić liczbę rdzeni i procesorów logicznych: Menedżer zadań → Wydajność → CPU), 16 GB RAM, RTX 3060 (bez znaczenia). WSL2 domyślnie bierze połowę RAM; limity zapisać w `.wslconfig` i w opisie warunków pomiaru. Wystarcza do budowy, demonstracji i pomiarów względnych; duże liczby tylko w chmurze.

## 11. Propozycja dla prowadzącego (szkic do wysłania)

> Proponuję projekt indywidualny: „Drop: skalowanie sklepu pod nagły ruch”. Punktem wyjścia jest backend sklepu z ograniczonym stanem magazynowym, który buduję w ramach pracy magisterskiej (ASP.NET Core, PostgreSQL, Docker). Wkładem projektu jest warstwa skalowania i jej zmierzenie: wiele instancji API za reverse proxy, cache w Redisie, ochrona bazy przed zalewem zapisów (pooler, bramka „wyprzedane”, wirtualna poczekalnia), CI/CD w GitHub Actions, a w wersji rozszerzonej wdrożenie na AWS z autoskalowaniem. Projekt weryfikuje cztery hipotezy (skalowanie odczytów, brak skalowania zapisów na gorącym produkcie, skuteczność kontroli wpuszczania, opóźnienie autoskalowania przy nagłym skoku) testami obciążeniowymi k6, z kontrolą, że system nigdy nie sprzedaje ponad stan. Zakres minimalny oddam do [data], rozszerzenia według postępów. Frontend pomijam, chyba że jest wymagany.

## 12. Pliki do załączenia w czacie projektu

- `kontekst_projektu_drop.md` (ten plik, nadrzędny dla projektu).
- `kontekst_projektu_api_i_decyzje.md` (wersja 2) i `DB_KONTEKST.md` (wersja 5): kontrakt API, model danych, seed, niezmiennik.
- Aktualny kontekst sesji magisterki (`kontekst_sesji_modul_N.md`): stan kodu, wnioski z nauki C#.
- Zip solucji z tagu `course-base` (gdy będzie gotowy).
- `ex2` (README lub zip): poprzednie ćwiczenie z LB, modelem otwartym i load sheddingiem.
- Przykładowy zakres przedmiotu (tematy/wykłady), jeśli jest.
