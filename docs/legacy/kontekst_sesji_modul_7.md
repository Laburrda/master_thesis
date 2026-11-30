# Kontekst sesji: nauka C#/.NET przez budowę API (magisterka), moduł 7

> Stan na 2026-11-28. Nadrzędne: `kontekst_projektu_api_i_decyzje.md` (plik główny) i `DB_KONTEKST.md`. Ten plik opisuje postęp, tryb pracy i notatki z sesji.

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
- **`UseHttpsRedirection` daje `307`** z `http` na `https` (profil `https`). Zdecydować: testy tylko po `http` (typowe w sieci Dockera) czy `https` w obu wariantach (koszt TLS, podwójne żądania przy przekierowaniu).
- **`X-Correlation-Id`** (kontrakt 6.1: opcjonalny, API generuje, propagowany do zdarzeń i logów) jeszcze niezrobiony; wymagany od początku wariantu zdarzeniowego. Sprawdzić, czy wykorzystać wbudowany `traceparent` (W3C Trace Context), który VS już wysyła.
- Precyzja czasu: odpowiedź `201` ma 7 cyfr ułamka (.NET), duplikat z bazy 6 (PostgreSQL). Opcjonalnie obcinać `createdAt` do mikrosekund w kontrolerze.
- Komunikat walidacji ma klucz z C# (`Quantity:`), nie z JSON; kosmetyka w fabryce błędów.
- Kontrakt milczy o: `GET /products/abc`, `GET /orders/abc` (puste `404` z ograniczenia trasy), `minPrice > maxPrice`, kolejności błędów (błędne body + brak nagłówka → `VALIDATION_ERROR`, bo walidacja modelu działa przed akcją).
- `[ProducesResponseType]` na akcjach (dokumentacja OpenAPI).
- **Worker (moduł 8+):** scope przez `await using var scope = scopeFactory.CreateAsyncScope();` (`UnitOfWork` jest tylko `IAsyncDisposable`); każda wiadomość w `try/catch`.
- **Do poprawy w pliku głównym:** przykłady „Produkt 1”/„elektronika” (seed angielski), liczba gorących produktów (1..100, nie 1..5), układ projektów (Clean Architecture zamiast `Shop.Data`; ewentualnie osobne `Shop.Api.Sync`/`Shop.Api.Event`, patrz niżej).

## Następne zadania
**Moduł 7: punkt decyzyjny** (plik główny, sekcja 12, pkt 4; decyzje właściciela, przed wariantem zdarzeniowym):
1. Redis/CQRS dla `stockAvailable` (sekcja 8): tak/nie.
2. Decyzja 2: topologia i zasoby (instancje API, LB, worker, limity per kontener czy na system).
3. Decyzja 3: `GET /orders/{id}` przed przetworzeniem (404 vs wiersz PENDING).
4. Decyzja 4: `orderId` w wariancie zdarzeniowym (deterministyczny z klucza, żeby powtórzenie przed przetworzeniem zwracało ten sam `orderId`).
5. **Nowe:** układ projektów dla dwóch wariantów: dwa projekty Api (`Shop.Api.Sync`, `Shop.Api.Event`) czy jeden z przełącznikiem w konfiguracji; gdzie trafia `Shop.Worker`.

**Moduł 8: wariant zdarzeniowy:** RabbitMQ w compose, `RabbitMQ.Client` (zweryfikować aktualne, asynchroniczne API), publisher confirms, kolejka durable, manual ack po commicie, `prefetch` w konfiguracji, correlation ID, worker wołający TEN SAM `PurchaseHandler`, te same testy funkcjonalne.

## Jak zaczynamy
Wklejam ten plik, plik główny i DB_KONTEKST. Zaczynamy od modułu 7: omówienie konsekwencji decyzji 1–5, potem moje wybory.
