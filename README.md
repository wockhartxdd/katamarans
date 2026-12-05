# Аренда катамаранов

Система бронирования катамаранов из нескольких микросервисов. Клиент выбирает судно, дату и время, оплачивает бронь и получает подтверждение на e-mail. Администратор парка ведёт каталог. Сервисы общаются по HTTP, данные хранятся в PostgreSQL, часто читаемые данные кэшируются в Redis, всё запускается через Docker Compose.

## 1. Описание системы

**Пользователи**
- **Клиент**: смотрит каталог, видит занятые интервалы, бронирует катамаран на дату и время, оплачивает, получает письмо, смотрит и отменяет свои брони.
- **Администратор парка**: добавляет суда, меняет цену и статус (`available` / `maintenance`), удаляет суда, видит все брони и журнал уведомлений. Доступ по ключу `X-Admin-Key`.

**Минимальный сценарий:** администратор добавляет катамаран → клиент бронирует на дату и время → оплата проходит → клиент получает письмо → клиент видит бронь → отменяет её.

## 2. Архитектура

```
Клиент / Администратор
        │  HTTP :8080, HTTPS :8443
        ▼
   Gateway (Nginx: маршрутизация, TLS, лимит запросов)
        │
        ├──► Catalog Service ───────► Redis (кэш каталога)
        │         │                   PostgreSQL (таблица Catamarans)
        │         ▲
        └──► Booking Service ───────► Redis (кэш доступности)
                  │ │ │               PostgreSQL (таблица Bookings)
                  │ │ └─ HTTP ──► Payment Service (имитация платёжной системы)
                  │ └─── HTTP ──► Notifications Service ──SMTP──► Mailpit (почтовый сервис)
                  └───── HTTP ──► Catalog Service
```

Схемы C4 (Context, Container, Component): `docs/architecture.drawio`, экспорт `docs/architecture.png`.

## 3. Сервисы

| Сервис | Ответственность | API |
|---|---|---|
| `gateway` | Единая точка входа, маршрутизация, HTTPS (самоподписанный сертификат), лимит 20 запросов/с, раздача страницы | `/`, `/health` |
| `catalog-service` | Каталог катамаранов в PostgreSQL, кэш списка в Redis (TTL 60 с). Изменения только для администратора | `GET /catamarans`, `GET /catamarans/{id}`, `POST/PUT/DELETE` (admin) |
| `booking-service` | Брони на дату и время: проверка катамарана в Catalog, проверка пересечения слотов, оплата, уведомление. Кэш занятых интервалов в Redis (TTL 30 с) | `POST /bookings`, `GET /bookings?customer=`, `GET/DELETE /bookings/{id}`, `GET /availability/{id}` |
| `payment-service` | Имитация внешней платёжной системы: карта `0000` отклоняется, остальные одобряются | `POST /pay` |
| `notifications-service` | Отправляет письмо клиенту по SMTP, ведёт журнал уведомлений (только admin) | `POST /notify`, `GET /notifications` (admin) |
| `mailpit` | Почтовый сервис-ловушка: принимает письма по SMTP, показывает их в браузере | UI `http://localhost:8025` |
| `redis` | Кэш каталога и доступности | порт 6379 в сети |
| `db` | PostgreSQL 16, база `app`, том `db_data` | порт 5432 в сети |

Взаимодействие: Gateway → Catalog / Booking / Notifications; Booking → Catalog (проверка судна), Booking → Payment (оплата), Booking → Notifications (письмо); Notifications → Mailpit (SMTP); Catalog и Booking → Redis и PostgreSQL.

## 4. Технологии

.NET 8 (Minimal API), Entity Framework Core, Npgsql, StackExchange.Redis, PostgreSQL 16, Redis 7, Nginx, Mailpit, Docker, Docker Compose, HTML/CSS/JS, Git.

## 5. Структура проекта

```
katamarans/
├── gateway/                 # Dockerfile, nginx.conf, html/index.html
├── catalog-service/         # Dockerfile, CatalogService.csproj, Program.cs
├── booking-service/         # Dockerfile, BookingService.csproj, Program.cs
├── notifications-service/   # Dockerfile, NotificationsService.csproj, Program.cs
├── payment-service/         # Dockerfile, PaymentService.csproj, Program.cs
├── docs/                    # схемы C4, примеры запросов, результаты проверки
├── docker-compose.yml
├── .env.example             # пример ADMIN_KEY
├── db-password.txt          # пароль БД (не хранится в git)
└── README.md
```

## 6. Запуск

Нужны Docker и Docker Compose.

1. Создайте файл с паролем БД (он в `.gitignore`):

```powershell
Set-Content -NoNewline -Path db-password.txt -Value "ваш_пароль"
```

2. По желанию задайте ключ администратора (по умолчанию `admin123`): создайте файл `.env` со строкой `ADMIN_KEY=ваш_ключ`.

3. Запуск:

```powershell
docker compose up -d --build
docker compose ps
```

Должны работать 8 контейнеров: `gateway`, `catalog-service`, `booking-service`, `notifications-service`, `payment-service`, `mailpit`, `redis`, `db`.

4. Откройте:
- `http://localhost:8080/` — приложение (HTTPS: `https://localhost:8443/`, браузер предупредит о самоподписанном сертификате);
- `http://localhost:8025` — почтовый ящик с письмами клиентам.

Остановка:

```powershell
docker compose down        # данные сохраняются
docker compose down -v     # удалить и данные (том db_data)
```

## 7. Конфигурация (environment)

| Переменная | Сервисы | Назначение |
|---|---|---|
| `ASPNETCORE_URLS` | все .NET-сервисы | Порт внутри контейнера |
| `POSTGRES_SERVER`, `POSTGRES_USER`, `POSTGRES_DB` | catalog, booking, db | Подключение к БД |
| `POSTGRES_PASSWORD_FILE` | catalog, booking, db | Путь к секрету с паролем |
| `REDIS_URL` | catalog, booking | Адрес Redis |
| `CATALOG_URL`, `PAYMENT_URL`, `NOTIFICATIONS_URL` | booking | Адреса других сервисов |
| `SMTP_HOST`, `SMTP_PORT`, `MAIL_FROM` | notifications | Почтовый сервер |
| `ADMIN_KEY` | catalog, booking, notifications | Ключ администратора |

Пароль БД хранится в Docker secret (`db-password.txt`). Если Redis недоступен, сервисы продолжают работать, читая данные из PostgreSQL.

## 8. Проверка работы

Готовый сценарий с командами: `docs/curl-examples.md`. Основные результаты:

- каталог изменяет только администратор (без ключа — 401);
- бронь на занятое время — 409, оплата с картой `0000` — 402, успешная бронь — 201 и письмо в Mailpit;
- клиент видит только свои брони, администратор — все;
- второй запрос каталога обслуживается из Redis (в логах `catalog-service`: «список отдан из кэша Redis»);
- более 20 запросов в секунду с одного адреса получают 429.

### Сохранение данных после перезапуска

```powershell
docker compose down
docker compose up -d
curl.exe "http://localhost:8080/bookings?customer=Ivan"
```

Брони на месте, потому что данные лежат в томе `db_data`. После `docker compose down -v` список пуст.

### Результаты проверки

Вывод команд и скриншоты: `docs/compose-ps.txt`, `docs/scenario-output.txt`.

## 9. Логи

```powershell
docker compose logs -f booking-service payment-service notifications-service
```

## 10. Ограничения учебного проекта

- Роли реализованы ключом администратора, а не полноценной авторизацией. Клиент идентифицируется именем брони.
- Платёжная система и почтовый сервис имитируются контейнерами `payment-service` и `mailpit`.
- Сертификат HTTPS самоподписанный.
- Сервисы используют одну общую БД (требование задания), каждый работает со своей таблицей.
