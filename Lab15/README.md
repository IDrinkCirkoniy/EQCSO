# ЛР №15 — Защита ПО от нелегального копирования (LicenseServer + Listok Pro)

## Структура
- `LicenseServer/` — Web API сервер активации (`http://localhost:5055`) с БД SQLite (`licenses.db`), генератором ключей `XXXX-XXXX-XXXX` и подписью лицензии приватным ключом `private.pem` (RSA-3072, SHA-256 + PSS).
- `Listok/` — настольное WPF-приложение из репозитория преподавателя с ограничением Pro-функций (форматирование текста и сохранение в `.rtf`), кнопкой «Активировать Pro», получением `HardwareId` через `System.Management` (`Win32_BaseBoard`) и проверкой подписи лицензии через `public.pem`.

## Запуск
1. Запустите сервер активации (при старте он создаст БД и выведет 5 ключей в консоль, а также откроет Scalar UI на `http://localhost:5055`):
```powershell
cd LicenseServer
dotnet run
```
2. Запустите приложение `Listok`:
```powershell
cd Listok
dotnet run
```
3. В окне `Listok` нажмите **«Активировать Pro»**, введите любой свободный ключ из консоли сервера (или из `GET http://localhost:5055/keys`) — разблокируются форматирование и сохранение в `.rtf`, а подписанный файл `license.json` сохранится рядом с программой.
