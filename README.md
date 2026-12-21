# RAW Selector

Простое настольное приложение для Windows: открыть папку со снимками Panasonic Lumix (`.RW2`), просмотреть кадры, поставить рейтинг от 1 до 5 звёзд и экспортировать выбранные фото в JPEG.

Исходные RAW-файлы не изменяются.

## Возможности

- Выбор папки и лента миниатюр
- Крупный предпросмотр (встроенный JPEG из RAW, с поворотом по EXIF)
- Клавиатура: стрелки ← →, клавиши `1`–`5` для рейтинга, `0` — сброс, пробел — отметить кадр
- Фильтр: все / без оценки / с оценкой / 3★+ / 4★+ / 5★ / отмеченные
- Экспорт в JPEG по рейтингу и/или по отметкам. Экспорт декодирует RAW через Magick.NET (LibRaw), а не копирует встроенное превью

## Как запустить на Windows

Нужен [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) или новее.

```powershell
git clone https://github.com/Fastkore/RAW-selector.git
cd RAW-selector
dotnet run --project src/RawSelector
```

Сразу открыть папку:

```powershell
dotnet run --project src/RawSelector -- "D:\DCIM\107_PANA"
```

Сборка одного exe (нужен .NET 8 Runtime, если не self-contained):

```powershell
dotnet publish src/RawSelector -c Release -r win-x64 --self-contained true -o publish
```

Затем запустите `publish\RawSelector.exe`.

Проверка декодирования без окна:

```powershell
dotnet run --project src/RawSelector -- --decode "C:\photos\P1080880.RW2" "C:\photos\out.jpg"
```

## Где хранятся рейтинги

1. Рядом со снимками: `.raw-selector-ratings.json` в открытой папке
2. Резервная копия: `%LocalAppData%\RAW-selector\<хеш-пути>.json`

Если карта памяти только для чтения, остаётся копия в AppData. Сами `.RW2` не пишутся.

## Ограничения

- Основной формат — Panasonic `.RW2` (также подхватываются `.RAW` и `.RWL` в той же папке)
- Предпросмотр использует встроенный JPEG камеры; полный RAW нужен только при экспорте
- Очень новые камеры зависят от поддержки LibRaw в Magick.NET
- Нет каталога, облака и учётных записей — только локальная папка
