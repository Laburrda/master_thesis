# Kontekst projektu: decyzje i kontrakt API (wersja 2, 2026-11-30)

> **Zmiany względem wersji 1 (2026-10-14):** wpisane decyzje z `DB_KONTEKST.md` (sekcja 6) i z modułu 7 (punkt decyzyjny): układ projektów (sekcja 3), brak LB i równy budżet zasobów (5.1, 9.5, 11), `GET /orders/{id}` = `404` do przetworzenia (5.2, 6.2), deterministyczny `orderId` (5.2, 6.1, 7.3), model danych bez FK na `orders.product_id` (7.1), parametry seeda (9.7), angielskie przykłady w kontrakcie (6.2), aktualny stan prac (12).

> Ten plik jest nadrzędnym źródłem prawdy o decyzjach projektowych i kontrakcie API. Ma być załączany do każdej sesji z agentem (Claude Code). Jeśli coś w rozmowie lub w kodzie różni się od tego pliku, obowiązuje plik. Zmiany decyzji wprowadza wyłącznie właściciel projektu i aktualizuje ten plik.

Dokumenty uzupełniające (nie zmieniają niczego, co jest tu ustalone):
- `plan_pracy_magisterskiej.md`: temat, teza, harmonogram, zakres.
- Baza wiedzy z bibliografii: https://claude.ai/artifact/VWhJjfgzvvB2MFv5Aajf5w (uzasadnienia metodologiczne i ryzyka).

Oznaczenia statusu decyzji:
- **[USTALONE]**: nie zmieniać bez zgody właściciela.
- **[DOMYŚLNE]**: przyjęte robocze rozwiązanie, wdrażać, ale zgłosić, jeśli okaże się problematyczne.
- **[OTWARTE]**: jeszcze nie rozstrzygnięte, nie implementować na własną rękę, zapytać.

---

## 0. Zasady pracy agenta (czytać najpierw)

1. **Nie rozszerzaj zakresu.** To środowisko badawcze, nie platforma sklepowa. Nie dodawaj endpointów, encji, uwierzytelniania, koszyka, płatności, frontendu ani żadnej logiki spoza tego pliku.
2. **Nie optymalizuj wydajności na własną rękę** (cache, dodatkowe indeksy, batchowanie, zmiany pul połączeń, równoległość). To, co jest mierzone, nie może się zmieniać po cichu. Każdy parametr wpływający na wydajność (rozmiar puli połączeń, `prefetch`, timeouty, limity Kestrela, liczba konsumentów) ma być w konfiguracji i opisany w dokumentacji.
3. **Oba warianty (synchroniczny i zdarzeniowy) muszą współdzielić logikę biznesową.** Różnią się wyłącznie tym, gdzie i kiedy ta sama logika jest wywoływana (patrz sekcja 5 i 7).
4. **Kontrakt API jest wspólny** dla obu wariantów. Dozwolone różnice opisano w sekcji 6.3 i tylko te.
5. **Brak endpointów testowych w API** (reset, seed, statystyki). Seed, reset i weryfikacja poprawności odbywają się skryptami i bezpośrednio na bazie.
6. W razie konfliktu, niejasności lub pomysłu, który zmieniałby decyzję z tego pliku: zatrzymaj się i zapytaj.

---

## 1. Projekt w skrócie [USTALONE]

**Tytuł:** Wpływ stylu architektonicznego na skalowalność i latencję systemów pod obciążeniem: analiza porównawcza architektury synchronicznej i zdarzeniowej.

**Teza:** wraz ze wzrostem liczby równoległych użytkowników architektura zdarzeniowa wykazuje łagodniejszą degradację przepustowości niż synchroniczna, kosztem systematycznie wyższej latencji pojedynczego żądania, przy identycznym zakresie funkcjonalnym i gwarancji poprawności operacji na współdzielonym, ograniczonym zasobie.

**System referencyjny:** flash sale, czyli sprzedaż z ograniczonym stanem magazynowym (np. 5000 użytkowników vs 100 sztuk). Tylko backend.

**Dwa porównywane systemy:**
- **Synchroniczny:** klient czeka na pełny wynik zakupu, łącznie z zapisem do bazy.
- **Zdarzeniowy:** API przyjmuje żądanie, publikuje zdarzenie do RabbitMQ i odpowiada bez czekania na przetworzenie; worker przetwarza zakup.

**Definicja "architektury zdarzeniowej" w tej pracy:** asynchroniczne przekazywanie wiadomości typu fire-and-forget (nadawca nie czeka na odpowiedź). To NIE jest RPC przez broker (kolejka żądań plus kolejka odpowiedzi, klient czeka) ani pub/sub typu fanout. Wzorzec konsumpcji: work queue (competing consumers).

---

## 2. Stack technologiczny

| Element | Decyzja | Status |
|---|---|---|
| Język / platforma | C# na .NET 10 (LTS) | [USTALONE] |
| API | ASP.NET Core Web API, kontrolery (nie minimal API) | [DOMYŚLNE] |
| Styl kodu | `async/await` w całości; zakaz blokującego czekania (`.Result`, `.Wait()`, `.GetAwaiter().GetResult()`) | [USTALONE] |
| Baza | PostgreSQL | [DOMYŚLNE] |
| Dostęp do danych | EF Core do odczytów (mapowanie na istniejące tabele, bez migracji; schemat i seed ze skryptów SQL, `DB_KONTEKST.md`); operacja zakupu jako surowy SQL (sekcja 7) | [USTALONE] |
| Broker | RabbitMQ, oficjalna biblioteka `RabbitMQ.Client` (bez MassTransit i podobnych nakładek, bo ukrywają ustawienia, które trzeba opisać) | [USTALONE] |
| Środowisko | Docker + docker compose, identyczne limity CPU/RAM per wariant | [USTALONE] |
| Generator obciążenia | k6 (uruchamiany poza kontenerami z limitami zasobów) | [DOMYŚLNE] |
| Cache / baza odczytowa | Redis (`StackExchange.Redis`), patrz sekcja 8 | [OTWARTE, rekomendacja: nie] |

Wersje bibliotek i API `RabbitMQ.Client` sprawdzać w aktualnej dokumentacji przed użyciem (API klienta zmieniało się na w pełni asynchroniczne).

---

## 3. Struktura rozwiązania [USTALONE, moduł 7]

Clean Architecture (zastępuje pierwotny układ z `Shop.Contracts`/`Shop.Data`):

```
src/Shop.sln
 Shop.Domain           // encje, enumy statusów
 Shop.Application      // handlery (PurchaseHandler, odczyty), DTO, abstrakcje (IUnitOfWork,
                       // IOrderRepository, IProductReader, IOrderReader), OrderIdGenerator,
                       // interfejs publikacji i rekord zdarzenia OrderRequested
 Shop.Infrastructure   // EF Core (tylko mapowanie), repozytoria (surowy SQL), UnitOfWork, Messaging (RabbitMQ)
 Shop.Api.Common       // biblioteka: wspólne kontrolery (produkty, GET /orders/{id}), kontrakty HTTP,
                       // kody błędów, walidacja nagłówków, konfiguracja pipeline (AddShopApi/UseShopApi)
 Shop.Api.Sync         // host: POST /orders -> PurchaseHandler
 Shop.Api.Event        // host: POST /orders -> publikacja OrderRequested -> 202
 Shop.Worker           // konsument RabbitMQ -> TEN SAM PurchaseHandler
 Shop.IntegrationTests
db/, scripts/          // schemat, seed, reset, weryfikacja (DB_KONTEKST.md)
loadtests/             // skrypty k6
docker-compose*.yml    // osobne pliki/profile dla wariantów
```

Zasada: `PurchaseHandler` (logika zakupu) i odczyty żyją w `Shop.Application`/`Shop.Infrastructure` i są współdzielone przez oba warianty. Hosty `Shop.Api.Sync` i `Shop.Api.Event` różnią się wyłącznie kontrolerem `POST /orders`. Odczyt produktu schowany za `IProductReader` (jedna implementacja z bazy; powód: sekcja 8).

Stan (2026-11-30): istnieje jeden projekt `Shop.Api`; rozdzielenie na `Shop.Api.Common` + `Shop.Api.Sync` to moduł 8a, `Shop.Api.Event` i `Shop.Worker` to moduł 8b.

---

## 4. Zakres funkcjonalny

### Wchodzi [USTALONE]
- Katalog produktów z limitowanym stanem (lista, szczegóły). Tylko odczyt, dane z seeda.
- Złożenie zamówienia na jeden produkt (zapis z dekrementacją stanu, rywalizacja o zasób).
- Pobranie zamówienia.
- (Opcjonalnie, na końcu) dodanie recenzji jako zapis bez rywalizacji (grupa kontrolna).

### Świadomie wykluczone [USTALONE]
Frontend, uwierzytelnianie i autoryzacja (rejestracja, logowanie, tokeny), tabela użytkowników i adresów, koszyk, edycja/usuwanie recenzji, historia zamówień użytkownika, płatności, dodawanie/edycja produktów przez API, personalizacja, rabaty, wiele mikroserwisów, endpointy administracyjne i testowe.

Uzasadnienie (do pracy): uwierzytelnianie dodaje drogie CPU (hashowanie haseł), które zniekształciłoby pomiary; koszyk dodaje stan i wieloetapowy flow, niezwiązany z badaną zmienną.

---

## 5. Architektura obu wariantów

### 5.1 Wariant synchroniczny [USTALONE]

```
Klient -> API (Shop.Api.Sync) -> PurchaseHandler -> PostgreSQL
         <--------- odpowiedź z wynikiem końcowym ---------
```

`POST /orders` wykonuje całą logikę zakupu w ramach żądania i zwraca status końcowy (`CONFIRMED` lub `REJECTED`).

Bez load balancera, 1 instancja API [DOMYŚLNE, moduł 7]. Powód: badana zmienna to styl komunikacji, nie skalowanie poziome; LB przy jednej instancji tylko dokłada przeskok sieciowy, a dodany po jednej stronie zaburzałby porównanie. Skalowanie poziome jest tematem osobnego projektu na przedmiot (osobne repozytorium, nie wpływa na magisterkę).

### 5.2 Wariant zdarzeniowy [USTALONE, szczegóły niżej [DOMYŚLNE]]

```
Klient -> API (Shop.Api.Event) -> RabbitMQ (kolejka orders.requested) -> Shop.Worker -> PurchaseHandler -> PostgreSQL
         <- 202 PENDING (po potwierdzeniu publikacji)
```

Szczegóły:
- API waliduje tylko kształt żądania i nagłówki, wylicza `orderId` (sekcja 6.1), publikuje zdarzenie `OrderRequested` i zwraca `202` ze statusem `PENDING`. API nie czyta ani nie pisze bazy na ścieżce zakupu. [USTALONE, moduł 7]
- `OrderRequested` niesie: `orderId`, `userId`, `idempotencyKey`, `productId`, `quantity`, `createdAt`, `correlationId`. Worker bierze `orderId` z wiadomości (nie wylicza go ponownie). [USTALONE]
- Worker woła ten sam `PurchaseHandler`; handler commituje wewnątrz, więc ack następuje po powrocie z handlera. Wynik `Duplicate` (ponowne dostarczenie) i `KeyReused` (ten sam klucz z inną treścią): ack + log (dla `KeyReused` ostrzeżenie z `correlationId`). [DOMYŚLNE]
- `202` zwracane dopiero po **potwierdzeniu publikacji przez brokera** (publisher confirm), czyli "przyjęte" oznacza "broker przyjął". [DOMYŚLNE]
- Kolejka trwała (durable), wiadomości trwałe (persistent), ręczne potwierdzanie (manual ack) **po** zatwierdzeniu transakcji w bazie. [DOMYŚLNE]
- Dostarczanie jest at-least-once, więc worker musi być **idempotentny** (unikalny klucz w bazie, sekcja 7). [USTALONE]
- `prefetch`, liczba konsumentów i równoległość workera: parametry konfiguracyjne, domyślnie 1 instancja workera, wartości zapisać do dokumentacji. [DOMYŚLNE]
- Zamówienie pojawia się w bazie dopiero po przetworzeniu przez workera, od razu w stanie końcowym (`PENDING` istnieje tylko w niezatwierdzonej transakcji workera). Ta sama własność obowiązuje w wariancie synchronicznym. [USTALONE, moduł 7]
- Każde zdarzenie niesie `correlationId` (z żądania klienta), umieszczany w nagłówkach wiadomości i we wszystkich logach. Wdrożyć od początku budowy wariantu zdarzeniowego. [USTALONE]
- Monitorować długość kolejki jako dodatkową metrykę (obserwacja kontroli przepływu RabbitMQ pod przeciążeniem). [DOMYŚLNE]
- Odczyty (`GET`) w wariancie zdarzeniowym NIE przechodzą przez brokera (klient potrzebuje wyniku od razu). [USTALONE]

### 5.3 Idempotencja w obu wariantach [USTALONE]
Ten sam mechanizm w obu wariantach (nagłówek `Idempotency-Key` plus unikalne ograniczenie w bazie), żeby koszt idempotencji nie obciążał tylko jednej strony porównania. Automatyczne ponowienia po stronie klienta/LB w testach: wyłączone (lub identyczne w obu wariantach, zapisać w metodologii).

---

## 6. Kontrakt API

Baza ścieżek: `/online-store-api/v1`. JSON w UTF-8, pola w camelCase, czasy w ISO-8601 UTC, statusy i kody jako teksty WIELKIMI LITERAMI.

### 6.1 Wspólne

**Nagłówki:**

| Nagłówek | Gdzie wymagany | Opis |
|---|---|---|
| `X-User-Id` | `POST /orders`, `POST /products/{id}/reviews` | dodatnia liczba całkowita (long); identyfikator użytkownika bez uwierzytelniania, nie weryfikowany względem żadnej tabeli |
| `Idempotency-Key` | `POST /orders` | tekst do 64 znaków (zalecany UUID); unikalny per użytkownik per zamówienie |
| `X-Correlation-Id` | opcjonalny we wszystkich | jeśli brak, API generuje; propagowany do zdarzeń i logów |

**Format błędu** (dla każdego kodu 4xx/5xx):
```json
{ "error": { "code": "VALIDATION_ERROR", "message": "opis czytelny dla człowieka" } }
```
Kody błędów: `VALIDATION_ERROR`, `MISSING_HEADER`, `PRODUCT_NOT_FOUND`, `ORDER_NOT_FOUND`, `IDEMPOTENCY_KEY_REUSED`, `INTERNAL_ERROR`.

**Identyfikatory:** `productId` to `long`; `orderId` to UUID wersji 5 (RFC 9562, SHA-1) wyliczany przez API deterministycznie z `"{userId}:{idempotencyKey}"` i stałej przestrzeni nazw, w obu wariantach (`OrderIdGenerator` w `Shop.Application`). Ponowienie z tym samym kluczem zawsze daje ten sam `orderId`, także w wariancie zdarzeniowym przed przetworzeniem i przy wielu instancjach API. Stałej przestrzeni nazw i formatu nazwy nie wolno zmieniać. [USTALONE, moduł 7]

### 6.2 Endpointy [USTALONE zakres; szczegóły pól [DOMYŚLNE]]

#### 1. `GET /products`
Lista produktów. Wyłącznie odczyt.

Parametry zapytania:

| Parametr | Domyślnie | Opis |
|---|---|---|
| `page` | 1 | numer strony, >= 1 |
| `pageSize` | 20 | 1..100 |
| `sort` | `name` | `name` lub `price` |
| `order` | `asc` | `asc` lub `desc` |
| `category` | brak | dokładne dopasowanie nazwy kategorii |
| `minPrice`, `maxPrice` | brak | zakres ceny (włącznie) |

Sortowanie zawsze z dodatkowym kluczem `id` (stabilna paginacja).

`200`:
```json
{
  "items": [ { "id": 1, "name": "Product 1", "category": "electronics", "price": 199.99 } ],
  "page": 1,
  "pageSize": 20,
  "totalItems": 2000
}
```
Lista celowo **nie zawiera stanu magazynowego** (stan jest tylko w szczegółach produktu; patrz sekcja 8).

#### 2. `GET /products/{id}`
`200`:
```json
{ "id": 1, "name": "Product 1", "category": "electronics", "price": 199.99, "stockAvailable": 100 }
```
`404` z `PRODUCT_NOT_FOUND`, gdy produkt nie istnieje.

#### 3. `POST /orders`
Składa zamówienie na **jeden produkt**. Nagłówki: `X-User-Id`, `Idempotency-Key` (oba wymagane).

Żądanie:
```json
{ "productId": 1, "quantity": 1 }
```
Walidacja: `productId` > 0, `quantity` w zakresie 1..5. Naruszenie daje `400 VALIDATION_ERROR` (w obu wariantach, po stronie API).

Odpowiedź (to samo ciało w obu wariantach):
```json
{
  "orderId": "3f2b8c1e-9d4a-4c7e-8a55-1b2c3d4e5f60",
  "productId": 1,
  "quantity": 1,
  "status": "CONFIRMED",
  "rejectionReason": null,
  "createdAt": "2026-10-14T10:00:00Z",
  "processedAt": "2026-10-14T10:00:00Z"
}
```
- `status`: `PENDING` | `CONFIRMED` | `REJECTED`
- `rejectionReason`: `null` | `OUT_OF_STOCK` | `PRODUCT_NOT_FOUND`
- `processedAt`: `null` dopóki `PENDING`
- `createdAt`: moment przyjęcia żądania przez API (w wariancie zdarzeniowym przenoszony w zdarzeniu)

Kody odpowiedzi:

| Sytuacja | Synchroniczny | Zdarzeniowy |
|---|---|---|
| Zamówienie potwierdzone | `201`, `CONFIRMED` | n/d (wynik później) |
| Brak towaru / brak produktu | `409`, `REJECTED` + `rejectionReason` | n/d (wynik później) |
| Przyjęte do przetworzenia | n/d | `202`, `PENDING` |
| Powtórzenie z tym samym kluczem (ten sam użytkownik i treść) | `200` z istniejącym zamówieniem (ten sam `orderId`) | `200` z istniejącym zamówieniem lub `202`, wymagane: ten sam `orderId`, brak podwójnego zamówienia |
| Ten sam klucz z inną treścią | `422 IDEMPOTENCY_KEY_REUSED` | niewykrywalne w API (API nie czyta bazy): `202` z tym samym `orderId`; worker ignoruje (ack + ostrzeżenie w logu), `GET` pokazuje pierwotne zamówienie. Ograniczenie wariantu do opisania w pracy. |
| Błąd walidacji / brak nagłówka | `400` | `400` |

#### 4. `GET /orders/{id}`
`200` z ciałem jak wyżej. `404 ORDER_NOT_FOUND`, gdy nieznane.

W wariancie zdarzeniowym zamówienie zwraca `404 ORDER_NOT_FOUND`, dopóki worker go nie przetworzy. [USTALONE, moduł 7] Koszt (do wniosków): klient po `202` nie odróżni „jeszcze nieprzetworzone” od „nie istnieje”. Odrzucona alternatywa (API zapisuje wiersz `PENDING` przed publikacją): wymagałaby zmiany `PurchaseHandler` (worker zawsze trafiałby w konflikt), wprowadza dual write (osierocone `PENDING`, naprawa = outbox) i dokłada zapis do bazy w API. Harness NIE polega na pollingu tego endpointu, bo latencję end-to-end liczy się po fakcie z `createdAt`/`processedAt` w bazie.

#### 5. `POST /products/{id}/reviews` [OPCJONALNE, implementować na samym końcu]
Zapis bez rywalizacji, grupa kontrolna, poza główną macierzą testów. Nagłówek `X-User-Id`.

Żądanie: `{ "rating": 5, "comment": "tekst do 500 znaków" }`, `rating` w 1..5.
Odpowiedź: `201` `{ "id": 1, "productId": 1, "userId": 7, "rating": 5, "comment": "...", "createdAt": "..." }`.
Zachowanie w wariancie zdarzeniowym (analogicznie do zamówień: `202` + przetworzenie przez workera) do doprecyzowania przy implementacji. Nie implementować przed zamówieniami.

### 6.3 Dozwolone różnice między wariantami [USTALONE]
Wyłącznie: (a) kod HTTP `201`/`409` vs `202` w `POST /orders` oraz (b) wartość `status` w chwili odpowiedzi (`CONFIRMED`/`REJECTED` vs `PENDING`). Ścieżki, nagłówki, walidacja, formaty ciała i błędów są identyczne.

---

## 7. Model danych i logika zakupu

### 7.1 Tabele [USTALONE; szczegóły i nazwy constraintów w `DB_KONTEKST.md`]

```
products: id bigint PK, name text, category text, price numeric(10,2),
          stock_initial int, stock_available int CHECK (stock_available >= 0)
          indeksy: category, price, name (te same w obu wariantach)

orders:   id uuid PK (UUIDv5, sekcja 6.1), user_id bigint, product_id bigint (BEZ FK),
          quantity int 1..5, status text, rejection_reason text NULL,
          idempotency_key varchar(64), created_at timestamptz, processed_at timestamptz NULL,
          UNIQUE (user_id, idempotency_key),
          CHECK: REJECTED <=> rejection_reason; PENDING <=> brak processed_at

reviews:  id bigint PK, product_id bigint FK, user_id bigint, rating int,
          comment text, created_at timestamptz     (opcjonalne)
```
Brak tabeli użytkowników. Odrzucone zamówienia też są zapisywane (pełny log do weryfikacji). Brak FK na `orders.product_id`, bo zamówienie jest wstawiane przed dekrementacją i zapisywane są też odrzucenia `PRODUCT_NOT_FOUND`; istnienia produktu pilnuje `verify_db.sh`. `reviews` zakomentowane w schemacie.

### 7.2 Niezmiennik poprawności [USTALONE]
Dla każdego produktu: suma `quantity` zamówień `CONFIRMED` <= `stock_initial` oraz `stock_available = stock_initial - suma(CONFIRMED)` i `stock_available >= 0`. To jest własność *safety*, nigdy nie może być naruszona w żadnym wariancie. Weryfikacja po każdym przebiegu testu skryptem bezpośrednio na bazie (bez endpointu).

### 7.3 Logika zakupu (`PurchaseHandler`, jedna implementacja dla obu wariantów) [USTALONE]

Implementacja: `PurchaseHandler` (Application) orkiestruje kroki przez `IUnitOfWork` (granica transakcji) i `IOrderRepository` (surowy SQL, metody zwracają `bool`, nie stan magazynu). Wynik: `PurchaseResult(Outcome, OrderDto?)`, `Outcome` = `Processed` | `Duplicate` | `KeyReused`; mapowanie na HTTP w kontrolerze (worker nie zna HTTP).

W jednej transakcji bazodanowej (poziom izolacji domyślny, wystarczający dzięki atomowemu `UPDATE`):
1. Wstaw rekord zamówienia (`PENDING`) przez `INSERT ... ON CONFLICT DO NOTHING` **bez wskazania ograniczenia** (przy deterministycznym `id` duplikat narusza naraz PK i `UNIQUE (user_id, idempotency_key)`; zmiana w module 8a, wraz z testem równoległych duplikatów). Konflikt oznacza duplikat: odczytaj istniejące zamówienie; ta sama treść (`productId`, `quantity`) → `Duplicate` z istniejącym zamówieniem, inna → `KeyReused`; bez commita.
2. Warunkowa dekrementacja jednym zapytaniem:
   ```sql
   UPDATE products
   SET stock_available = stock_available - @q
   WHERE id = @id AND stock_available >= @q;
   ```
3. Zmieniono 1 wiersz: status `CONFIRMED`. Zmieniono 0 wierszy: sprawdź istnienie produktu → `REJECTED` z `OUT_OF_STOCK` albo `PRODUCT_NOT_FOUND`. Ustaw `processed_at` (po ewentualnym czekaniu na blokadę wiersza). Zatwierdź transakcję.

Zakaz stosowania "najpierw odczytaj stan, potem zapisz" (wyścig). Zakaz ręcznych blokad aplikacyjnych.

---

## 8. Odczyty i Redis (CQRS) [OTWARTE, rekomendacja z modułu 7: nie w magisterce]

**Stan rozmowy (moduł 7):** rekomendacja „nie” z dwóch powodów: (1) czas, faza 4 jest pełna; (2) przeniesienie części odczytów do Redisa zmniejsza rywalizację odczytów z zakupami w Postgresie, czyli mechanizm, dzięki któremu scenariusz mieszany pokazuje różnicę architektur (9.2), co rozmywałoby porównanie. Szew `IProductReader` zostaje; w pracy CQRS jako świadomie odrzucone rozszerzenie / dalsze prace. Redis jest realizowany w osobnym projekcie na przedmiot (osobne repozytorium). Formalna decyzja właściciela: do wpisania.

**Stan domyślny (obowiązuje do czasu decyzji):** odczyty (`GET /products`, `GET /products/{id}`) czytają bezpośrednio z PostgreSQL w obu wariantach, za interfejsem `IProductReader` z jedną implementacją (baza). Redis NIE jest implementowany.

**Rozważane rozszerzenie (kandydat):** CQRS w OBU wariantach, czyli osobny model odczytowy w Redisie tylko dla `stockAvailable` w `GET /products/{id}`:
- Synchroniczny: po zatwierdzeniu transakcji API od razu aktualizuje Redis (w tym samym żądaniu).
- Zdarzeniowy: po zatwierdzeniu transakcji worker aktualizuje Redis.
- Baza pozostaje jedynym źródłem prawdy; zakup zawsze sprawdza i dekrementuje stan w bazie, nigdy w Redisie.
- Stan tylko maleje, więc aktualizacja kopii może mieć semantykę "ustaw, jeśli nowa wartość jest niższa" (odporność na duplikaty i zmianę kolejności bez numerów wersji).
- Ryzyko "dual write" (baza zatwierdzona, aktualizacja Redisa zgubiona): krótki TTL plus test zgodności Redis z bazą po każdym przebiegu.
- Nowa metryka: świeżość odczytu (opóźnienie od zatwierdzenia zakupu do zmiany w Redisie; liczba odczytów pokazujących dostępność przy stanie 0).
- Teza o poprawności zyskałaby drugi wymiar: bezpieczeństwo (nie sprzedać ponad stan) vs świeżość (spektrum spójności; nie powoływać się wprost na CAP, bo środowisko nie ma partycji sieciowych; dopuszczalne spektrum spójności Kleppmanna i PACELC, źródła do zweryfikowania).
- Macierz warunków pozostaje 20; rośnie analiza, nie liczba warunków.

Agent: do czasu wyraźnej decyzji właściciela nie dodawaj Redisa, tylko utrzymuj interfejs odczytu gotowy na drugą implementację.

---

## 9. Metodologia (skrót do implementacji harnessu)

### 9.1 Macierz [USTALONE]
2 architektury x 2 typy obciążenia x 5 skal = 20 warunków, min. 5 powtórzeń każdy. Skala (symulowani użytkownicy): 10 / 100 / 1000 / 5000 / 10000.

### 9.2 Scenariusze
- **Write-heavy (flash sale):** użytkownicy równolegle składają `POST /orders` na pulę gorących produktów (id 1..100, po 100 sztuk). Każda próba ma unikalny `Idempotency-Key`. [USTALONE] `quantity = 1`, stała liczba prób K na VU (K ustalane w pilotażu). [USTALONE, DB_KONTEKST 6.7]
- **Read-heavy = ruch mieszany:** większość `GET` (lista i szczegóły), mały odsetek `POST /orders`. Proporcje wstępnie ok. 95% / 5% [DOMYŚLNE, do potwierdzenia]. `POST` tylko na gorące produkty, wyliczane deterministycznie z numeru VU i iteracji; `X-User-Id` = numer VU; nowy `Idempotency-Key` w każdej próbie; ponowienia wyłączone [DOMYŚLNE, DB_KONTEKST 7.4]. Uzasadnienie: odczyty nie przechodzą przez brokera, więc różnica architektur pojawia się dzięki zakupom, które w wariancie synchronicznym piszą do bazy bezpośrednio i konkurują z odczytami, a w zdarzeniowym idą przez kolejkę.
- **Czysty odczyt** jako punkt odniesienia: [OTWARTE], tani dodatek w harnessie.

### 9.3 Metryki [USTALONE]
Przepustowość (żądania/s), latencja p50/p95/p99 (opcjonalnie p75), odsetek błędów, **poprawność** (nadsprzedaż = 0, zgodność stanu z logiem zamówień, brak duplikatów), długość kolejki RabbitMQ (wariant zdarzeniowy).

### 9.4 Definicja czasu odpowiedzi w wariancie zdarzeniowym [USTALONE]
Raportować oba, w obu wariantach:
- **Czas odpowiedzi HTTP** (czas do przyjęcia żądania), mierzony przez k6.
- **Czas end-to-end do stanu końcowego** = `processed_at - created_at` z bazy (bez pollingu, żeby nie zniekształcać obciążenia).

### 9.5 Warunki kontrolowane [USTALONE]
**Budżet zasobów [USTALONE, moduł 7]:** równy budżet CPU/RAM dla całej warstwy aplikacyjnej: wariant synchroniczny = API; wariant zdarzeniowy = API + worker + RabbitMQ łącznie w tym samym budżecie (odpowiedź na zarzut „worker to dodatkowe zasoby”). Baza poza tym budżetem, z identycznymi limitami w obu wariantach. Podział budżetu w wariancie zdarzeniowym, `prefetch`, rozmiar puli Npgsql itp. strojone w pilotażu dla obu wariantów, potem zamrożone i opublikowane. Suma limitów zostawia zasoby dla k6 i systemu. API i worker uruchamiane w kontenerach (limity działają tylko tam; .NET odczytuje limit CPU z cgroup, co wpływa na pulę wątków i GC – zapisać w metodologii). Komunikacja tylko po `http` (bez przekierowania na `https`) [DOMYŚLNE].

Identyczne limity CPU/RAM kontenerów, ten sam sprzęt, identyczny wolumen i seed danych, identyczne indeksy, identyczne żądania API, jeden niezależny generator obciążenia dla obu wariantów (poza kontenerami z limitami), rozgrzewka przed pomiarem, ten sam dzień pomiarowy dla grupy testów. Wszystkie parametry konfiguracyjne (pule połączeń, prefetch, timeouty, liczba wątków/instancji) zapisane dla odtwarzalności i opisane jako zagrożenia dla trafności ("jedna technologia jako reprezentant paradygmatu").

### 9.6 Model obciążenia [DOMYŚLNE]
Główny: model zamknięty (stała liczba użytkowników, uzasadnienie: flash sale ma ograniczoną liczbę realnych klientów). Dodatkowo co najmniej jeden scenariusz w modelu otwartym (k6 `arrival-rate`) jako kontrola spójności wniosków i obrona przed coordinated omission. Kryterium "degradacji/przeciążenia" (np. p95 > X ms lub odsetek błędów > Y%) zdefiniować PRZED fazą eksperymentów [OTWARTE].

### 9.7 Seed i reset [USTALONE, DB_KONTEKST 3]
Deterministyczny seed (bez `random()`), identyczny dla obu wariantów: 2000 produktów (`Product 1` .. `Product 2000`) w 10 kategoriach po angielsku; gorące id 1..100 ze stanem 100 (razem 10 000 sztuk); pozostałe ze stanem 100 000. Pula `X-User-Id` dla k6: 1..10000. Reset i seed między przebiegami skryptem (`scripts/reset_db.sh` = `docker compose down -v` + `up --wait`), nie endpointem. Weryfikacja: `scripts/verify_db.sh` po każdym przebiegu.

---

## 10. Zagrożenia z literatury, które wpływają na implementację

- **At-least-once w RabbitMQ:** możliwe duplikaty, stąd idempotentny konsument (unikalny indeks w bazie). Osobny mały test: zabicie workera w trakcie przetwarzania i sprawdzenie, czy nie ma duplikatów ani nadsprzedaży.
- **Brak obserwowalności między usługami:** `correlationId` od początku, w nagłówkach wiadomości i logach.
- **Kontrola przepływu (backpressure) RabbitMQ:** pod przeciążeniem broker może spowalniać producentów, więc wariant "asynchroniczny" zacznie się zachowywać synchronicznie. Monitorować i opisać.
- **Pula połączeń i blokada wiersza gorącego produktu** to naturalne wąskie gardła w ASP.NET Core z `async/await` (wątek jest zwalniany na czas czekania na bazę). Parametry (np. rozmiar puli Npgsql) są świadomie ustawiane i dokumentowane.
- Wyniki z innych badań nie są przenoszone liczbowo (zależą od implementacji).

---

## 11. Otwarte decyzje (nie rozstrzygać samodzielnie)

1. **Redis / CQRS** (sekcja 8): rekomendacja „nie”, formalna decyzja do wpisania.
2. ~~Zasoby i topologia~~: ROZSTRZYGNIĘTE (moduł 7): 1 API, bez LB, 1 worker, równy budżet warstwy aplikacyjnej (5.1, 9.5). Otwarte pozostają konkretne wartości limitów i podział budżetu: ustalane w pilotażu, zamrażane przed eksperymentami.
3. ~~`GET /orders/{id}` przed przetworzeniem~~: ROZSTRZYGNIĘTE (moduł 7): `404` do czasu przetworzenia (6.2).
4. ~~Idempotencja po stronie API w wariancie zdarzeniowym~~: ROZSTRZYGNIĘTE (moduł 7): deterministyczny UUIDv5 (6.1).
5. **Proporcje scenariusza mieszanego** (rozmiar seeda i gorące produkty rozstrzygnięte, 9.7).
6. **Kryteria degradacji** (progi p95 / odsetek błędów) i definicja przeciążenia; zapisać przed pilotażem/eksperymentami.
7. **Czysty odczyt** jako scenariusz odniesienia.

---

## 12. Sugerowana kolejność prac

1. ✅ Faza 2: kontrakt API i model danych (ten plik), repozytorium, docker compose z PostgreSQL, seed.
2. ✅ Wariant synchroniczny z endpointami 1-4 (moduły 0–6).
3. ✅ Testy funkcjonalne wariantu synchronicznego, w tym 100 równoległych zakupów przy stanie 5 bez nadsprzedaży.
4. ✅ **Punkt decyzyjny** (moduł 7): decyzje 2-4 rozstrzygnięte, Redis z rekomendacją „nie”.
5. ▶ Moduł 8a: rozdzielenie Api (sekcja 3), UUIDv5, `ON CONFLICT` bez celu + test duplikatów, Dockerfile API. Moduł 8b: RabbitMQ, `Shop.Api.Event`, `Shop.Worker`, ten sam zestaw testów funkcjonalnych + test zabicia workera.
6. Harness (k6, skrypty weryfikacji poprawności, zbieranie metryk), potem eksperymenty.
7. Endpoint recenzji (opcjonalnie), jeśli zostanie czas.
