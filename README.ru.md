# Show Ping

[**English**](README.md)

> [!IMPORTANT]
> **Официальная поддержка плагинов в Hearthstone Deck Tracker (HDT) отключена 30 ноября 2026 года.**
>
> В версиях HDT 1.61+ этот плагин работает в связке с **[HDT-Plugin-Loader](https://github.com/numbereleven-a/HDT-Plugin-Loader)** (портативный лаунчер для Windows x64, не требует прав администратора).
>
> [Скачать HDT-Plugin-Loader](https://github.com/numbereleven-a/HDT-Plugin-Loader/releases/latest) · [Официальное объявление HearthSim](https://help.hearthsim.net/en/articles/18470784-what-s-changing-about-plugins-in-hdt)

ShowPing — плагин для [Hearthstone Deck Tracker](https://github.com/HearthSim/Hearthstone-Deck-Tracker), который показывает задержку до игрового сервера Hearthstone в отдельном оверлее поверх игры.

Предназначен для версии HDT под Windows.

## Скриншоты

### Варианты оверлея

![Варианты оверлея ShowPing](images/network_data_variants_combined.png)

### Настройки

![Настройки ShowPing](images/options.png)

## Возможности

- Показывает задержку до игрового сервера Hearthstone в формате `PING`
- Показывает процент неудачных проверок соединения (`CHECK FAIL`)
- Может скрывать индикатор сбоев, пока не обнаружены проблемы с соединением
- Подсвечивает жёлтым при 10–20% неудачных проверок и красным от 30% и выше
- Компактный режим оверлея
- Опциональный показ IP-адреса сервера матча
- Опциональный показ игрового региона
- Отдельный перемещаемый оверлей HDT с возможностью закрепления позиции
- Живой перемещаемый предпросмотр при настройке отображения
- Настройка прозрачности, масштаба текста (75%–150%) и толщины шрифта
- Настраиваемый интервал проверок от 2 до 10 секунд
- Ручная проверка обновлений из окна настроек

## Как это работает

ShowPing определяет текущий игровой сервер Hearthstone по активному сетевому соединению процесса игры и измеряет задержку TCP-подключения к этому адресу (каждая проверка открывает короткое TCP-соединение и сразу закрывает его после замера).

ICMP-пинг не используется — подпись `PING` служит простым обозначением задержки до сервера матча. Проверка обновлений выполняется только вручную по нажатию кнопки в настройках.

## Настройка

Откройте в окне HDT:

`PLUGINS -> Show Ping` (или `PLUGINS -> Управление плагинами... -> ShowPing -> Settings`)

Доступные настройки:

- Показывать пинг сервера
- Показывать неудачные проверки (`CHECK FAIL`) и опцию «Показывать только при проблемах»
- Показывать IP сервера и игровой регион
- Компактный режим
- Закрепление позиции оверлея
- Толщина шрифта, масштаб текста и прозрачность оверлея
- Интервал проверок

Позицию оверлея можно перетаскивать мышкой, когда закрепление снято.

## Установка (HDT 1.61+)

Поскольку 30 ноября 2026 года официальная поддержка плагинов в Hearthstone Deck Tracker была отключена, плагин устанавливается и запускается через **[HDT-Plugin-Loader](https://github.com/numbereleven-a/HDT-Plugin-Loader)**:

1. Скачайте последний релиз плагина:
   https://github.com/numbereleven-a/HDT-Show-Ping/releases/latest
2. Распакуйте `ShowPing.dll` в `%appdata%\HearthstoneDeckTracker\Plugins` (создайте папку `Plugins`, если её нет).
3. Скачайте и распакуйте **[HDT-Plugin-Loader](https://github.com/numbereleven-a/HDT-Plugin-Loader/releases/latest)** в любую удобную папку.
4. Запустите HDT через `HDT-Plugin-Loader.exe` — управление и настройки **Show Ping** появятся в верхнем меню **`PLUGINS`**.

Если плагин не появился, откройте **Свойства** файла `ShowPing.dll` и нажмите **Разблокировать**.

## Скачать

[![GitHub Latest](https://img.shields.io/github/v/release/numbereleven-a/HDT-Show-Ping)](https://github.com/numbereleven-a/HDT-Show-Ping/releases/latest)
[![GitHub Downloads](https://img.shields.io/github/downloads/numbereleven-a/HDT-Show-Ping/total)](https://github.com/numbereleven-a/HDT-Show-Ping/releases)

## ☕ Поддержать разработку

Если проект оказался полезен, вы можете поддержать его дальнейшее развитие.

- **Boosty** — [boosty.to/numbereleven](https://boosty.to/numbereleven)
- **Telegram Wallet** — USDT в сети TON

![QR-код кошелька TON](.github/assets/TON.png)

~~~
UQCPR4mSZ_FgQ54Ng-0pHg8ZuBA3OtPQFccw9CKCyFGWBPFU
~~~

Спасибо за поддержку!
