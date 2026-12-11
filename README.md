# Relay — Real-time Desktop Translator for Windows 10/11

**Relay** is a native Windows desktop translator built with C#, .NET 10 LTS, WPF, Windows UI Automation, and ONNX Runtime. It integrates cleanly into everyday messaging across **Discord**, **Discord Phoenix**, **Telegram**, **Steam**, and any other Windows application — without modifying third-party clients, injecting code, logging keystrokes, or reading passwords.

**Relay — Language without barriers.**

---

## Quick Start

### Option 1 — Portable Edition (Recommended, zero dependencies)
No `.NET` runtime installation or API keys required. Quantized offline **Russian ↔ English** MarianMT ONNX models are pre-bundled.

1. Open `dist\Relay-1.0.0-win-x64-portable\` (or extract `dist\Relay-1.0.0-win-x64-portable.zip`).
2. Run **`Relay.exe`**.
3. Use **`Alt + T`** (translate highlighted text), **`Alt + G`** (translate & replace outgoing message), **`Alt + Q`** (Quick Translate floating bar), **`Alt + L`** (toggle Live Translation), **`Alt + R`** (open Relay), or **`Esc`** (dismiss floating popup).

### Option 2 — Windows x64 Per-User Installer
1. Open `dist\Relay-1.0.0-win-x64-installer\` (or extract `dist\Relay-1.0.0-win-x64-installer.zip`).
2. Double-click **`Install-Relay.cmd`** (no Administrator / UAC elevation required).
3. Installs to `%LOCALAPPDATA%\Programs\Relay`, creates Start Menu & Desktop shortcuts, and registers Relay cleanly in **Windows Settings → Installed Apps** with full uninstaller support.

### Option 3 — Local Download Website
A standalone interactive download & showcase site lives in `website\`:
1. Double-click **`website\Open-Website.cmd`** (starts a zero-dependency local server at `http://127.0.0.1:4173/` and serves both ZIP bundles from `dist\`), or open `website\index.html` directly.

### Option 4 — Build & Test from Source
Requires **.NET 10 SDK (LTS)** on Windows x64:

```powershell
dotnet restore Relay.sln
dotnet build Relay.sln -c Release
dotnet test src\Relay.Tests\Relay.Tests.csproj
```

To package a self-contained Windows x64 release:
```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build-release.ps1 -IncludeBundledRuEnModels
```

---

## Implemented Features

### 1. Live Translation & Incoming Translation
- **Live Outgoing Preview (`Alt + L`)**: Watches only the currently focused, non-password editable text field via **Windows UI Automation** (zero global `WH_KEYBOARD_LL` keylogging). After a configurable typing pause (`150–1500 ms`, default `280 ms`), displays a compact frameless non-focus-stealing preview beside the input box.
- **One-Key Outgoing Replacement & Undo (`Alt + G`)**: Replaces the outgoing draft or highlighted selection with the translation **without ever pressing Enter or auto-sending**, and preserves an instant **Undo** snapshot (one-click Undo in the overlay).
- **Incoming Selection Translation (`Alt + T`)**: Captures highlighted text safely, preserves and restores the user's previous clipboard contents, detects source language automatically, and renders the translation in the floating overlay with one-click Copy.
- **Token & Formatting Preservation**: `TokenProtector` deterministically preserves Discord mentions (`<@123>`, `<#123>`, `<@&123>`, `<a:emoji:123>`), `@handles`, URLs, inline/fenced code blocks, `:shortcodes:`, Unicode emojis, and line breaks across all providers.
- **Smart Language Detection**: Automatically detects the real language of every single message (stripping URLs, mentions, code spans, and game titles first) and automatically flips the target to your **Native Language** whenever an incoming `Auto` message is already in your target language — zero manual swapping while chatting back and forth.
- **Quick Translate Popup (`Alt + Q`)**: Lightweight Spotlight-style floating input bar that opens without loading the main window (`Enter` copies & closes, `Ctrl + Enter` pastes directly into your previous chat without sending, `Esc` dismisses).
- **Game Mode**: Auto-detects active PC games (Roblox, Minecraft, CS2, Valorant, Dota 2, Fortnite, etc.) or toggles manually to pause background UI Automation polling, shorten ONNX idle unload to `15 s` (`45 s` default outside games), pause tray telemetry (`0.00%` CPU), and optionally route game chat to `Fast Online` (`0 MB` ONNX RAM).
- **App Profiles**: Per-app target language, translation style, and US Slang overrides for Discord, Discord Phoenix, Telegram, Steam, PC Games, and Universal Mode.
- **Instant Phrase Fast-Path (`<1 ms`, `0 MB` model RAM)**: `InstantChatDictionary` translates ~140 high-frequency Discord/Roblox/gaming phrases (`го в роблокс`, `чд?`, `хз`, `спс`, `wyd rn`, `brb`, `no cap`, etc.) instantaneously without even loading ONNX weights into RAM (skipped in `Literal` mode).
- **Direct US Slang Output (`RU → EN`)**: Optional one-click toggle on Overview, Translator, and Settings converts Russian→English translations directly into authentic American chat shorthand (`wyd`, `rn`, `idk`, `tbh`, `ngl`, `brb`, `thx`, `btw`, `lmk`, `rdy`, `tmrw`, `u`, `ur`, `hop on`).
- **American & Chat Slang / Abbreviation Decoding**: `SlangNormalizer` (enabled by default in **Settings → Window & behavior**, skipped in `Literal` mode) translates 150+ American texting abbreviations, Gen-Z idioms, and gaming terms (`wyd`, `rn`, `idk`, `tbh`, `ngl`, `fr fr`, `no cap`, `cooked`, `lowkey`, `sus`, `aight bet`, `deadass`, `brb`, `afk`, `omw`, `lmk`, `hmu`, `mb`, `nvm`, `smh`, `iykyk`, `imo`, `gg`, `ez`, `diff`, `finna`, `gonna`, `wanna`, etc.) plus Russian/CIS chat abbreviations (`ку`, `чд`, `хз`, `ща`, `мб`, `крч`, `кста`, `го катку`, `спс`, `жиза`, `имба`, `тильтанул`, `изи`, `афк`) and protects game titles (`Roblox`, `Robux`, `Minecraft`, `CS2`, `Valorant`, etc.) accurately across all engines.

### 2. Translation Styles
- **Natural** — fluent everyday phrasing preserving intent and tone.
- **Casual** — relaxed, informal chat register.
- **Gaming** — gamer callouts, slang, and multiplayer terminology.
- **Professional** — polite, clear business register.
- **Literal** — close translation with minimal paraphrasing.

### 3. Modular Translation Engine
| Provider | Offline | API Key Storage | Style Depth | Notes |
| --- | --- | --- | --- | --- |
| **Local MarianMT (ONNX)** | Yes (100% offline once downloaded) | None required | Neural MT + US Slang | 22 verified HuggingFace quantized `Xenova/opus-mt-*` KV-Cache pairs + built-in `OnnxLmHeadOptimizer` INT8 LM-head graph rewrite (~5× faster CPU decoding) + `<1 ms` instant phrase fast-path + automatic English pivot + idle RAM unloading. |
| **Fast Online (Free)** | No (privacy opt-in) | None required | Neural MT + US Slang | Zero-API-key fast online mode (`~150–300 ms`, `0 MB` local model RAM, full language coverage including Polish & Korean output), gated by Privacy settings. |
| **Gemini API** | No | Credential Manager / DPAPI | Full style & slang | Uses the official **Gemini Interactions API v1** (`POST /v1/interactions`) with `gemini-4-hydrogen`, `gemini-3.5-flash-lite`, or `gemini-4-neon`, `store: false`, and zero deprecated sampling parameters. |
| **OpenAI API** | No | Credential Manager / DPAPI | Full style & slang | Supports `gpt-4.1-mini`, `gpt-4o-mini`, `gpt-4.1`, and custom OpenAI-compatible base URLs. |
| **DeepL API** | No | Credential Manager / DPAPI | Formality mapping | Auto-detects Free (`:fx`) vs Pro endpoints and maps Professional/Casual styles to DeepL formality. |
| **Google Cloud Translation** | No | Credential Manager / DPAPI | Standard Neural MT | Official v2 REST API with `X-Goog-Api-Key` header auth and 100+ languages. |

### 4. Interface & Native Windows Integration
- **8 Structural & Visual Design Themes**: Switch instantly between **Obsidian** (Graphite · Rounded), **Midnight** (Nordic Slate · Emerald), **Monolith** (True OLED · Sharp `3px` · `Bahnschrift` · square switches), **Terminal** (`Cascadia Mono` · `5px` Cyan Dev HUD), **Espresso** (Warm Charcoal · `Georgia` Serif Display), **Rosewood** (Plush `16px` Dusk Plum · Rose dot navigation), **Porcelain** (Daylight Light · Cobalt), and **Alabaster** (Warm Paper · `Georgia` Serif · Forest Sage). Each theme transforms typography, corner geometry, switch shapes, border weights, sidebar indicators, and the frameless floating overlay silhouette.
- **Native Windows 11 DWM Mica / Acrylic** backdrop with Windows 10 solid fallback, custom adaptive vector Relay mark & multi-resolution `.ico`, and PerMonitorV2 multi-monitor DPI awareness.
- **4 Focused Views**: **Overview**, **Translator**, **Integrations** (live running-process detection for Discord, Discord Phoenix, Telegram, Steam, PC Games, and Universal Mode), and **Settings** (8-theme gallery, Compact/Mini overlay sizing, Local ONNX pack manager, Fast Online mode, API key vault, interactive hotkey recorder with duplicate + Win32 OS conflict detection, startup, and privacy).
- **Frameless Floating Overlay**: Compact (`316 px`) or Mini (`268 px`) borderless capsule (`BorderThickness=0`), non-activating (`WS_EX_NOACTIVATE` + `WM_MOUSEACTIVATE`), draggable, pin-able, smoothly animated, clamped to the active monitor's DPI-aware working area, and dismissed via on-demand `Escape`.
- **System Tray**: Native Win32 `Shell_NotifyIconW` tray icon (no `System.Windows.Forms` overhead).

### 5. Privacy & Security Guarantees
- API keys are encrypted via **Windows Credential Manager** (`CredWriteW` / `CredReadW`) with automatic **Windows DPAPI (`CurrentUser`)** fallback — never stored in `settings.json`.
- Cloud providers are gated behind an explicit **Allow Cloud Translation Providers** privacy opt-in (offline-only by default).
- Password, PIN, OTP, 2FA, and credit-card fields are excluded automatically (`IsPassword` + sensitive field heuristics).
- Translation history is **disabled by default**; repeated translations use a volatile in-memory LRU cache cleared on exit.
- Never modifies Discord/Steam files, never reads tokens, never injects DLLs, never intercepts network traffic.

---

## Architecture

```text
Relay/
├── Relay.sln
├── src/
│   ├── Relay.Core/        # Domain models, TokenProtector, LanguageDetector, LRU Cache,
│   │                      # SentencePieceTokenizer (pure C# protobuf Unigram + BPE),
│   │                      # MarianOnnxSession (ONNX Runtime), MarianModelManager,
│   │                      # Gemini / OpenAI / DeepL / Google Cloud providers,
│   │                      # WindowsCredentialSecretStore (CredMan + DPAPI), Orchestrator
│   ├── Relay.Windows/     # Win32 interop, DWM Mica/Acrylic, GlobalHotkeyManager,
│   │                      # UiAutomationInputMonitor, ClipboardTextService + Undo,
│   │                      # ScreenPositionHelper (multi-monitor PerMonitorV2),
│   │                      # AppIntegrationRegistry, StartupManager, TrayIconService,
│   │                      # ProcessTelemetryService
│   ├── Relay.App/         # Native .NET 10 WPF shell, Dark/Light themes, vector icons,
│   │                      # Overview / Translator / Integrations / Settings views,
│   │                      # FloatingOverlayWindow, MVVM ViewModels
│   └── Relay.Tests/       # 27 xUnit unit & offline ONNX integration tests
└── scripts/               # Windows x64 Portable + Installer packaging scripts
```

---

## Measured Performance (Actual Measurements on Windows 11 x64)

Measured directly on the compiled application (zero synthetic numbers):

| Metric | Measured Result |
| --- | --- |
| **Idle RAM (Tray, Release self-contained, ONNX unloaded)** | `~36–61 MB` Working Set (`21.8–36 MB` after unload/trim) · `0.00%` CPU |
| **Active Local ONNX RAM (1 loaded model → auto-unloads after 45 s / 15 s in Game Mode)** | **`381 MB` Private / `405 MB` Working Set** (down from `978+ MB`, ~2.5–3× lower) → **`36 MB`** after idle unload |
| **Instant Phrase Fast-Path (`го в роблокс`, `чд?`, `хз`, `wyd rn`)** | **`< 1–2 ms`** (`0 MB` ONNX model RAM) |
| **Warm Local ONNX Translation (`ru → en` / `en → ru`, KV-Cache + INT8 LM-Head, 100% offline)** | **`237–506 ms`** (`Заходи в лобби, начинаем через минуту!` → **`237 ms`**; `го в роблокс или майнкрафт...` → `482 ms`) |
| **Cached Repeat Translation** | `0 ms` (in-memory LRU hit) |
| **Automated Test Suite (`Relay.Tests`)** | **`31 / 31 passed`** (includes offline ONNX RU↔EN, Smart Language Detection, US slang, game-name protection, InstantChatDictionary, and Fast Online tests) |

---

## Technical Limitations (Transparent Disclosure)

1. **Discord Phoenix**: Custom/hardened Discord Electron builds frequently restrict direct UI Automation input access. Relay intentionally defaults Discord Phoenix to **Safe Mode (Explicit Selection + Clipboard + Hotkeys: `Alt+T` / `Alt+G` + Undo)** rather than simulating unsupported live hooks.
2. **Steam Fullscreen-Exclusive In-Game Overlay**: Standard desktop WPF overlays cannot render on top of fullscreen-exclusive DirectX/Vulkan surfaces without graphics API hooking/DLL injection, which Relay strictly avoids. Relay works natively in Steam Desktop Chat, Friend Windows, and **Borderless Windowed** games.
3. **Local MarianMT Style Depth & Language Coverage**:
   - Local MarianMT ONNX models deliver accurate literal/natural offline neural translation; full tone/slang rewriting (such as **Gaming** slang or **Casual** phrasing) requires an LLM provider (**Gemini API** or **OpenAI API**).
   - Direct local ONNX output packs exist for English, Russian, Ukrainian, German, French, Spanish, Japanese, Italian, Dutch, Czech, and Chinese (plus Polish→English and Korean→English). Translating *into* Polish or Korean requires one of the cloud providers.
4. **Electron Accessibility Tree**: In standard Discord desktop, Live Translation (`Alt+L`) depends on Chromium exposing its accessible edit element via Windows UI Automation. If a client build does not expose `ValuePattern`/`TextPattern`, Relay gracefully falls back to `Alt+T` and `Alt+G`.
