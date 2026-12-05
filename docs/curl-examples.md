# Сценарий проверки (PowerShell: используйте `curl.exe`)

Ключ администратора по умолчанию `admin123` (задаётся переменной `ADMIN_KEY`).
HTTPS на порту 8443 использует самоподписанный сертификат, поэтому добавляйте `-k`.

```powershell
# 0. Проверка шлюза (HTTP и HTTPS)
curl.exe http://localhost:8080/health
curl.exe -k https://localhost:8443/health

# 1. Клиент не может изменить каталог -> 401
curl.exe -i -X POST http://localhost:8080/catamarans -H "Content-Type: application/json" -d '{\"name\":\"Sea Breeze\",\"capacity\":4,\"pricePerHour\":1500,\"status\":\"available\"}'

# 2. Администратор добавляет катамаран -> 201
curl.exe -X POST http://localhost:8080/catamarans -H "X-Admin-Key: admin123" -H "Content-Type: application/json" -d '{\"name\":\"Sea Breeze\",\"capacity\":4,\"pricePerHour\":1500,\"status\":\"available\"}'

# 3. Каталог (второй запрос берётся из кэша Redis, см. логи catalog-service)
curl.exe http://localhost:8080/catamarans
curl.exe http://localhost:8080/catamarans

# 4. Клиент бронирует на дату и время (оплата 4242 -> одобрена) -> 201
curl.exe -X POST http://localhost:8080/bookings -H "Content-Type: application/json" -d '{\"catamaranId\":1,\"customerName\":\"Ivan\",\"customerEmail\":\"ivan@example.com\",\"startTime\":\"2026-12-20T12:00:00Z\",\"hours\":2,\"paymentCard\":\"4242\"}'

# 5. То же время занято -> 409
curl.exe -i -X POST http://localhost:8080/bookings -H "Content-Type: application/json" -d '{\"catamaranId\":1,\"customerName\":\"Anna\",\"customerEmail\":\"anna@example.com\",\"startTime\":\"2026-12-20T13:00:00Z\",\"hours\":1}'

# 6. Другое время, оплата отклонена (карта 0000) -> 402
curl.exe -i -X POST http://localhost:8080/bookings -H "Content-Type: application/json" -d '{\"catamaranId\":1,\"customerName\":\"Anna\",\"customerEmail\":\"anna@example.com\",\"startTime\":\"2026-12-21T12:00:00Z\",\"hours\":1,\"paymentCard\":\"0000\"}'

# 7. Занятые интервалы катамарана
curl.exe http://localhost:8080/availability/1

# 8. Клиент видит только свои брони; без имени -> 401
curl.exe "http://localhost:8080/bookings?customer=Ivan"
curl.exe -i http://localhost:8080/bookings

# 9. Администратор видит все брони и уведомления
curl.exe http://localhost:8080/bookings -H "X-Admin-Key: admin123"
curl.exe http://localhost:8080/notifications -H "X-Admin-Key: admin123"

# 10. Письмо клиенту: откройте в браузере http://localhost:8025 (Mailpit)

# 11. Отмена брони владельцем
curl.exe -X DELETE "http://localhost:8080/bookings/1?customer=Ivan"

# 12. Логи сервисов
docker compose logs booking-service payment-service notifications-service
```

Проверка сохранения данных: `docker compose down`, затем `docker compose up -d` и
`curl.exe "http://localhost:8080/bookings?customer=Ivan"`.
