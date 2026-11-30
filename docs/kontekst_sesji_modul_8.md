# Kontekst sesji: nauka C#/.NET przez budowę API (magisterka), moduł 8

> Stan na 2026-11-30 (po module 7). Nadrzędne: `kontekst_projektu_api_i_decyzje.md` (plik główny, wersja 2) i `DB_KONTEKST.md` (wersja 5). Ten plik opisuje postęp, tryb pracy i notatki z sesji. Zastępuje `kontekst_sesji_modul_7.md`. Osobny projekt na przedmiot (kopia repo, prowadzony w osobnym czacie po ukończeniu modułu 8): `kontekst_projektu_drop.md`; jego zmiany nie dotyczą magisterki.

## Rola i sposób pracy
Jesteś moim nauczycielem programowania. Piszę aplikację samodzielnie i chcę ją zrozumieć. Pierwszy raz piszę cały projekt w C#. Mam kilka godzin w tygodniu, więc liczy się tempo.

**Tryb pracy (sprawdzony w modułach 5–6, zostaje):**
- **Mechanika** (stałe z kontraktu, rejestracje DI, konfiguracja, pliki `.http`, szkielety testów, drobne poprawki): gotowy kod albo dokładna specyfikacja „plik → zmień X na Y”, bez pytań. Poprawki zbierane **według ścieżek plików**.
- **Sedno** (transakcje, idempotencja, współbieżność, RabbitMQ, mapowanie wyników): piszę sam. Dostaję przykład C# na INNEJ domenie (biblioteka, koncert), specyfikację (plik, sygnatury, kroki), kryterium „zrobione” i 1–2 pytania. Przegląd mojego kodu: konkretne błędy z wyjaśnieniem dlaczego, potem poprawiam.
- **Decyzje projektowe:** najpierw konsekwencje każdej opcji w moim projekcie, rekomendacja, decyzja należy do mnie.
- **Dygresje:** jedno zdanie do notatek, idziemy dalej.
- Gdy nie odpowiem na pytanie, a blokuje to postęp: krótka odpowiedź, bez czekania.
- Po polsku. W kodzie (nazwy, komentarze, komunikaty) angielski, krótkie komentarze „dlaczego”. Fakty o wersjach i API weryfikować; jeśli wcześniejsza wskazówka była błędna, powiedzieć to wprost.
- Dokładne instrukcje narzędzi (Visual Studio 2026, psql, terminal, Docker), polskie i angielskie nazwy opcji.

## Stan projektu (Windows, VS 2026, .NET 10)
- Solution w `...\master_thesis\src`: Shop.Api, Shop.Domain, Shop.Application, Shop.Infrastructure, Shop.IntegrationTests. Referencje: Application→Domain, Infrastructure→Application, Api→Application+Infrastructure, IntegrationTests→Application+Infrastructure.
- Baza: PostgreSQL 17, `docker-compose.db.yml`, kontener `shop-postgres`. Wejście: `docker exec -it shop-postgres psql -U shop -d shop`. Connection string w appsettings Api, klucz `"Shop"`. Schemat i seed ze skryptów SQL, EF tylko mapuje (bez migracji).
- **Wariant synchroniczny KOMPLETNY** (kamień milowy fazy 3): endpointy 1–4 z kontraktu.

### Odczyt (moduły 0–4)
- `GET /products/{id}`, `GET /products` (filtry, sort, stronicowanie, drugi klucz `id`).
- `IProductReader` / `ProductReader` (internal, `Persistence/Reader`), handlery `GetProductHandler`, `ListProductsHandler`.
- `GET /orders/{id:guid}`: `IOrderReader` / `OrderReader`, `GetOrderHandler`, `404 ORDER_NOT_FOUND`.

### Zakup (moduły 5–6)
- **Application** (`Features/Orders`): `PurchaseCommand(OrderId, UserId, IdempotencyKey, ProductId, Quantity, CreatedAt)`, `OrderDto(OrderId, ProductId, Quantity, Status, RejectionReason?, CreatedAt, ProcessedAt?)`, `PurchaseOutcome { Processed, Duplicate, KeyReused }`, `PurchaseResult(Outcome, OrderDto? Order)`, `PurchaseHandler` (async, orkiestruje kroki).
- **Abstractions:** `IUnitOfWork` (`BeginAsync`, `CommitAsync`), `IOrderRepository` (`TryInsertPendingAsync`, `FindByKeyAsync`, `TryDecreaseStockAsync`, `ProductExistsAsync`, `MarkProcessedAsync`).
- **Kroki handlera:** Begin → `TryInsertPending` (false: `FindByKey`, porównanie ProductId+Quantity → `Duplicate` / `KeyReused`, bez commita; null po konflikcie → `InvalidOperationException`) → `TryDecreaseStock` (false: `ProductExists` → `OutOfStock` / `ProductNotFound`) → `processedAt = UtcNow` (po czekaniu na blokadę) → `MarkProcessed` → Commit → `Processed`.
- **Infrastructure** (`Persistence`): `UnitOfWork` (`IAsyncDisposable`, niezatwierdzona transakcja cofa się przy zamknięciu scope), `OrderRepository` (surowy SQL przez `ExecuteSqlInterpolatedAsync`, liczba wierszy), `DbEnumMapping` (enum ↔ `"PENDING"`, `"OUT_OF_STOCK"` itd.), `OrderConfiguration` (`ValueGeneratedNever`, konwertery przez `DbEnumMapping`), `DbSet<Order>`.
- **Api:** `OrderController`: nagłówki `X-User-Id` (`long?`) i `Idempotency-Key` (`string?`, max 64) → `400 MISSING_HEADER` / `VALIDATION_ERROR`; `CreateOrderRequest` z `[Range]` na parametrach konstruktora; mapowanie: Processed+Confirmed → `201` (`CreatedAtAction`, nagłówek `Location`), Processed+Rejected → `409`, Duplicate → `200`, KeyReused → `422 IDEMPOTENCY_KEY_REUSED`. `OrderId` i `CreatedAt` (UTC) tworzy kontroler.
- **Wspólne w Api:** `ErrorCodes` w `Shop.Api.Contracts.Errors` (6 kodów z kontraktu 6.1), enumy w JSON jako `UPPER_SNAKE_CASE` (`JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper)`), globalny `UseExceptionHandler` → `500 INTERNAL_ERROR` (szczegóły tylko w logach), fabryka błędów walidacji.
- **Rejestracja:** wszystko Scoped (`AddApplication`, `AddInfrastructure`).

## Decyzje z modułu 5 (do opisu w pracy)
- **Interfejs zakupu:** repozytorium + Unit of Work (opcja B). Handler w Application jawnie układa kroki, granicę transakcji wyznacza `IUnitOfWork`. Koszt: więcej typów; poprawność nadal zapewnia atomowy warunkowy UPDATE w bazie. Metody repozytorium zwracają `bool`, nie stan magazynu (chroni przed „odczytaj, potem zdecyduj”).
- **Wynik:** rekord z enumem `Outcome` (3 przypadki: potwierdzone i odrzucone to ten sam przypadek `Processed` z innym `status`). Mapowanie na HTTP w kontrolerze, bo worker nie zna HTTP.
- **Tożsamość zamówienia wyznacza klucz idempotencji**, nie wygenerowany `Guid` (przy duplikacie nowy `Guid` przepada, zwracany jest zapisany).

## Decyzje z modułu 7 (punkt decyzyjny, 2026-11-28)

1. **Redis/CQRS w magisterce:** [OTWARTE, rekomendacja: nie]. Powody: czas (faza 4 pełna) i ryzyko rozmycia różnicy w scenariuszu mieszanym (odczyty w Redisie zmniejszają rywalizację z zakupami w Postgresie). Szew `IProductReader` zostaje. Redis jest realizowany w projekcie na przedmiot, nie tutaj.
2. **Topologia i zasoby:** [DOMYŚLNE] 1 instancja API, **bez LB**, 1 worker, w obu wariantach (LB i skalowanie poziome przeniesione do projektu na przedmiot: jedna zmienna badana na pracę). [ZAAKCEPTOWANE] **Równy budżet CPU/RAM na całą warstwę aplikacyjną**: sync = API; event = API + worker + RabbitMQ w tym samym budżecie. Baza osobno, identyczne i zamrożone limity. Podział budżetu w wariancie zdarzeniowym (i rozmiar puli w synchronicznym) strojony w pilotażu, zamrażany i publikowany; to odpowiedź na zarzut „worker = dodatkowe zasoby”. Suma limitów zostawia rdzenie dla k6 i WSL2. Tylko `http` (bez `UseHttpsRedirection` poza Development). Potrzebne Dockerfile dla API i workera (limity działają tylko w kontenerze; .NET czyta limit CPU z cgroup, co zmienia pulę wątków i GC – zdanie do metodologii).
3. **`GET /orders/{id}` przed przetworzeniem:** [ZAAKCEPTOWANE] opcja (a), `404` do czasu przetworzenia. API tylko publikuje. `PENDING` istnieje wyłącznie w niezatwierdzonej transakcji workera, więc w obu wariantach zamówienie pojawia się w bazie od razu w stanie końcowym (symetria do opisania). `PurchaseHandler` bez zmian. Odrzucone (b): zepsułoby handler (worker zawsze trafia w konflikt), dual write (osierocone `PENDING`, naprawa = outbox), zapis do bazy w API zaciera różnicę wariantów. Koszt (a): klient po `202` nie odróżni „jeszcze nie” od „nie istnieje” – do wniosków.
4. **`orderId`:** [ZAAKCEPTOWANE] deterministyczny UUIDv5 z `"{userId}:{idempotencyKey}"` i stałej przestrzeni nazw, **w obu wariantach**. Wyliczany w API (czysta funkcja, bez stanu; działa też przy wielu instancjach), przenoszony w zdarzeniu; worker go NIE liczy, bierze z wiadomości. Powód: przy losowym `Guid` ponowienie przed przetworzeniem zwraca klientowi `orderId`, którego zamówienie nigdy nie powstanie (`404` na zawsze). .NET 10 nie ma wbudowanego v5 (tylko `Guid.CreateVersion7`) – własna implementacja w `Shop.Application/Features/Orders/OrderIdGenerator.cs` (mechanika, gotowy kod + test). Stałej przestrzeni nazw i formatu nazwy nigdy nie zmieniać. Ograniczenie: ten sam klucz z inną treścią jest w wariancie zdarzeniowym niewykrywalny w API; worker dostaje `KeyReused`, robi ack i loguje; `GET` pokazuje pierwsze zamówienie – opisać w pracy.
   - **Do zrobienia razem z 4:** `ON CONFLICT DO NOTHING` **bez celu** w `TryInsertPendingAsync` (duplikat narusza naraz PK i `uq_orders_user_idempotency`; z celem naruszenie PK przy wyścigu może dać wyjątek → `500`; niezweryfikowane, stąd test). Nowy test: 2 równoległe żądania z tym samym kluczem → jeden wiersz, ten sam `orderId`, brak `500`.
5. **Układ projektów:** [ZAAKCEPTOWANE] opcja B: `Shop.Api.Common` (class library z `FrameworkReference Microsoft.AspNetCore.App`: kontrakty, `ProductController`, `OrderQueryController` z `GET /orders/{id}`, walidacja nagłówków, `AddShopApi()`/`UseShopApi()`), `Shop.Api.Sync` i `Shop.Api.Event` (Program.cs + własny `OrderCommandController` z `POST`), `Shop.Worker` (Worker Service; Application + Infrastructure). Kontrolery z biblioteki ASP.NET Core wykrywa sam. Pułapka: `CreatedAtAction` do akcji w innym kontrolerze wymaga `controllerName`. Kod RabbitMQ w `Infrastructure/Messaging`, interfejs publikacji i rekord `OrderRequested` w Application. Szacunek: 1 sesja (2–4 h). Uwaga: `PurchaseHandler` commituje wewnątrz `ExecuteAsync`, więc „ack po commicie” = ack po powrocie z handlera.

**Wpisane do pliku głównego (wersja 2, 2026-11-30):** wszystkie powyższe decyzje oraz poprawki z `DB_KONTEKST.md`. Otwarte zostaje tylko formalne „nie” dla Redisa.

## Wyniki
- **Testy integracyjne** (`Shop.IntegrationTests/PurchaseTests.cs`, 6 zielonych, prawdziwa baza, produkt 2000, scope na zakup): pojedynczy zakup, brak produktu, brak towaru, duplikat (ten sam `OrderId`, stan spada raz), klucz z inną treścią, **100 równoległych zakupów przy stanie 5 → 5 CONFIRMED, 95 REJECTED/OUT_OF_STOCK, stan 0 (brak nadsprzedaży)**.
- **Testy ręczne** (`Shop.Api/orders.http`, #1–#10): wszystkie kody z kontraktu 6.2 zgodne.
- **Ślad SQL jednego zakupu:** `INSERT ... ON CONFLICT` → warunkowy `UPDATE products` → `UPDATE orders`; z BEGIN/COMMIT 5 rund do bazy (fragment logu do rozdziału o implementacji).
- **Zimny start:** pierwsze żądanie `processedAt - createdAt` ≈ 0,63 s, kolejne ≈ 19 ms (budowa modelu EF, pierwsze połączenie) → argument za rozgrzewką w metodologii.

## Wnioski z pracy (ważne)
- Api bez debuggera (Ctrl+F5) do testów; przed buildem zatrzymać Api (blokowane DLL). Zapis plików przed buildem.
- Błędy testuję plikiem `.http` w VS (cudzysłowy JSON w `curl.exe` w PowerShell sprawiają kłopoty); `curl.exe -i` do prostych GET.
- **Restart kontenera ≠ reset bazy.** Reset: `docker compose -f docker-compose.db.yml down -v` + `up -d --wait` (kasuje wolumen). Testy integracyjne i ręczne zmieniają dane (produkty 1, 2000) → reset przed pomiarami.
- Nazwy parametrów i nagłówków muszą dosłownie zgadzać się z kontraktem (serwer po cichu ignoruje nieznane; skopiowane nazwy z przykładu = `MISSING_HEADER`).
- Rekordy w MVC: atrybuty walidacji na **parametrach konstruktora**, bez `property:` (inaczej wyjątek przy wiązaniu).
- `Ok/Conflict/BadRequest/UnprocessableEntity/StatusCode(...)` zwracają odpowiedź; do środka tylko dane (DTO, `ErrorResponse`), nigdy inna odpowiedź.
- Typy wartościowe nullable (`long?`, `RejectionReason?`): kompilator nie zawęża po `is null`, trzeba `.Value`; `x ?? null` nic nie robi.
- Surowy SQL omija konwertery EF → enumy przez `DbEnumMapping.ToDb`. W SQL podwójne cudzysłowy = nazwa (kolumna), tekst w pojedynczych lub jako parametr `{ }`. `ON CONFLICT (...)` musi odpowiadać istniejącemu ograniczeniu unikalności.
- xUnit: testy jednej klasy po kolei, różne klasy równolegle → testy na wspólnym produkcie trzymać w jednej klasie.
- Wyjątek w żądaniu nie zabija instancji Api (500, kolejne żądania działają). W `BackgroundService` domyślnie zatrzymuje cały proces (`StopHost`).
- Npgsql: `timestamptz` tylko z `DateTimeOffset` o offsecie 0 (`UtcNow`).

## Otwarte, do notatek
- **Przed pomiarami:** Release, bez debuggera, środowisko inne niż Development, `"Microsoft.EntityFrameworkCore": "Warning"` (EF loguje każde zapytanie na Information), limity zasobów bazy, reset bazy, rozgrzewka.
- **`UseHttpsRedirection` daje `307`** z `http` na `https` (profil `https`). Decyzja [DOMYŚLNE, moduł 7]: tylko `http`; `UseHttpsRedirection` warunkowo, tylko w Development (moduł 8a, przy Dockerfile).
- **`X-Correlation-Id`** (kontrakt 6.1: opcjonalny, API generuje, propagowany do zdarzeń i logów) jeszcze niezrobiony; wymagany od początku wariantu zdarzeniowego. Sprawdzić, czy wykorzystać wbudowany `traceparent` (W3C Trace Context), który VS już wysyła.
- Precyzja czasu: odpowiedź `201` ma 7 cyfr ułamka (.NET), duplikat z bazy 6 (PostgreSQL). Opcjonalnie obcinać `createdAt` do mikrosekund w kontrolerze.
- Komunikat walidacji ma klucz z C# (`Quantity:`), nie z JSON; kosmetyka w fabryce błędów.
- Kontrakt milczy o: `GET /products/abc`, `GET /orders/abc` (puste `404` z ograniczenia trasy), `minPrice > maxPrice`, kolejności błędów (błędne body + brak nagłówka → `VALIDATION_ERROR`, bo walidacja modelu działa przed akcją).
- `[ProducesResponseType]` na akcjach (dokumentacja OpenAPI).
- **Worker (moduł 8+):** scope przez `await using var scope = scopeFactory.CreateAsyncScope();` (`UnitOfWork` jest tylko `IAsyncDisposable`); każda wiadomość w `try/catch`.

## Następne zadania
**Moduł 8a: przygotowanie (mechanika + drobne sedno), przed RabbitMQ:**
1. Rozdzielenie Api wg decyzji 5 (`Shop.Api.Common`, `Shop.Api.Sync`), testy ręczne `.http` i integracyjne nadal zielone.
2. `OrderIdGenerator` (UUIDv5) w kontrolerze zamiast `Guid.NewGuid()`, `ON CONFLICT DO NOTHING` bez celu, test równoległych duplikatów.
3. Dockerfile dla `Shop.Api.Sync`, `http` only, API w compose obok bazy.
4. **Tag punktu startowego projektu na przedmiot** (po pkt 1–3, przed RabbitMQ): `git tag course-base` (i `git push --tags`). Projekt na przedmiot startuje po ukończeniu całego modułu 8, ale kopia powstaje z tego tagu, więc nie zawiera RabbitMQ, a ma poprawki i Dockerfile.

**Moduł 8b: wariant zdarzeniowy:** RabbitMQ w compose, `RabbitMQ.Client` (zweryfikować aktualne, asynchroniczne API), publisher confirms, kolejka durable, wiadomości persistent, manual ack po powrocie z handlera, `prefetch` w konfiguracji, correlation ID (sprawdzić `traceparent`), `Shop.Api.Event` → `202 PENDING`, `Shop.Worker` wołający TEN SAM `PurchaseHandler` (`await using var scope = scopeFactory.CreateAsyncScope();`, każda wiadomość w `try/catch`), te same testy funkcjonalne + test zabicia workera w trakcie.

## Jak zaczynamy
Wklejam ten plik, plik główny i DB_KONTEKST. Zaczynamy od modułu 8a, pkt 1.
