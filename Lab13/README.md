# ЛР №13 — Хэширование паролей (SHA-256, соль, PasswordHasher + JWT)

## Запуск
```powershell
dotnet run
```
После запуска откройте в браузере `http://localhost:5013` (откроется Scalar UI).
База данных SQLite создаётся автоматически в файле `lab13.db`.

## Эндпоинты
- **5.1 (SHA-256 без соли):** `POST /sha256/register`, `POST /sha256/login`
- **5.2 (SHA-256 + случайная соль):** `POST /salt/register`, `POST /salt/login`
- **5.3 (PasswordHasher):** `POST /hasher/register`, `POST /hasher/login`
- **Просмотр БД:** `GET /users` — показывает `Username`, `Method`, `Salt`, `PasswordHash` всех пользователей.
- **Проверка JWT:** `GET /me` с заголовком `Authorization: Bearer <token>`.
