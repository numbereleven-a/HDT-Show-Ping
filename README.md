# Show Ping

[**Русская версия**](README.ru.md)

> [!IMPORTANT]
> **Hearthstone Deck Tracker (HDT) ended official plugin support on November 30, 2026.**
>
> Because HDT 1.61+ no longer loads plugins on its own, this plugin now works together with **[HDT-Plugin-Loader](https://github.com/numbereleven-a/HDT-Plugin-Loader)** (portable launcher for Windows x64, no admin rights required).
>
> [Download HDT-Plugin-Loader](https://github.com/numbereleven-a/HDT-Plugin-Loader/releases/latest) · [Read HearthSim's official announcement](https://help.hearthsim.net/en/articles/18470784-what-s-changing-about-plugins-in-hdt)

ShowPing is a plugin for [Hearthstone Deck Tracker](https://github.com/HearthSim/Hearthstone-Deck-Tracker) that displays Hearthstone server latency in a separate in-game overlay.

It is intended for the Windows version of HDT.

## Screenshots

### Overlay variants

![ShowPing overlay variants](images/network_data_variants_combined.png)

### Settings

![ShowPing settings](images/options.png)

## Features

- Shows Hearthstone server latency as `PING`
- Shows failed connection checks as `CHECK FAIL`
- Can hide failed checks until a connection problem is detected
- Uses yellow for 10-20% failed checks and red for 30% or more
- Compact overlay mode
- Optional endpoint IP display
- Optional game region display
- Separate movable HDT overlay
- Direct overlay dragging with position pinning
- Movable live overlay preview for display configuration
- Overlay opacity setting
- Text scale setting from 75% to 150%
- Font weight setting
- Configurable check interval from 2 to 10 seconds
- Manual update check from the settings window

## How it works

ShowPing detects the current Hearthstone game server from the active Hearthstone process connection and measures TCP connection latency to that endpoint. Each check opens a short TCP connection to the current server endpoint and closes it immediately after the result.

The plugin does not use ICMP ping. `PING` is shown as a simple user-facing label for the measured server connection latency.
Update checks are manual and only run when the update button in the settings window is pressed.

## Configuration

Open:

`PLUGINS -> Show Ping` (or `PLUGINS -> Manage Plugins... -> ShowPing -> Settings`)

Available settings:

- Show server ping
- Show failed checks
- Only show when detected
- Show endpoint IP
- Show region
- Compact mode
- Pin overlay position
- Font weight
- Text scale
- Overlay opacity
- Check interval

The overlay position can be moved by dragging when unlocked or using HDT's overlay unlock/move mode.
The settings preview is also movable and cycles through hidden, yellow, and red failed-check states.

## Installation (HDT 1.61+)

Because official plugin support was removed from Hearthstone Deck Tracker on November 30, 2026, install and run this plugin together with **[HDT-Plugin-Loader](https://github.com/numbereleven-a/HDT-Plugin-Loader)**:

1. Download the latest release from:
   https://github.com/numbereleven-a/HDT-Show-Ping/releases/latest
2. Extract `ShowPing.dll` into `%appdata%\HearthstoneDeckTracker\Plugins` (create the `Plugins` folder if it does not exist).
3. Download and extract **[HDT-Plugin-Loader](https://github.com/numbereleven-a/HDT-Plugin-Loader/releases/latest)** into any convenient folder.
4. Launch HDT via `HDT-Plugin-Loader.exe` and configure **Show Ping** from the **`PLUGINS`** menu in HDT's top bar.

If the plugin does not appear, right-click `ShowPing.dll`, open `Properties`, and click `Unblock`.

## Download

[![GitHub Latest](https://img.shields.io/github/v/release/numbereleven-a/HDT-Show-Ping)](https://github.com/numbereleven-a/HDT-Show-Ping/releases/latest)
[![GitHub Downloads](https://img.shields.io/github/downloads/numbereleven-a/HDT-Show-Ping/total)](https://github.com/numbereleven-a/HDT-Show-Ping/releases)

## ☕ Support development

If you find this project useful, you can support its continued development.

- **Boosty** — [boosty.to/numbereleven](https://boosty.to/numbereleven)
- **Telegram Wallet** — USDT on the TON network

![TON wallet QR code](.github/assets/TON.png)

~~~
UQCPR4mSZ_FgQ54Ng-0pHg8ZuBA3OtPQFccw9CKCyFGWBPFU
~~~

Thank you for your support!
