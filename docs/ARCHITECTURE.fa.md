# معماری KeyFix

نسخه سند: 1.0.0 — آذر/دی ۱۴۰۵

## نمای کلی

KeyFix یک برنامه WPF (.NET 8، x64) است که در System Tray اجرا می‌شود. هسته تبدیل و تشخیص مستقل از UI است و در `KeyFix.Core` قرار دارد. لایه ویندوز (Hook، Hotkey، UIAutomation، Clipboard، SendInput) در `KeyFix.App` قرار دارد.

```text
┌───────────────────────────── KeyFix.App (WPF / Win32) ─────────────────────────────┐
│  TrayService   MainWindow / Settings / Test / Suggestion                            │
│  KeyFixController ── GlobalInputHooks ── HotkeyManager                              │
│         │                  │                                                        │
│         │                  └── TypingBuffer (in-memory only)                        │
│         ├── FixService ── SelectionService ── ClipboardService / TextInjection       │
│         ├── UndoService                                                             │
│         └── AutoFixAnalyzer / DictionaryStore                                       │
└─────────────────────────────────────────────────────────────────────────────────────┘
                                    │
┌──────────────────────────── KeyFix.Core ────────────────────────────────────────────┐
│ WindowsLayoutProvider / KeyboardLayout / LayoutPair / DirectionDetector              │
│ LanguageDictionary / AutoFixAnalyzer / TokenGuard                                   │
│ TypingBuffer / HotkeyGesture / AppSettings / FixRecord                               │
└─────────────────────────────────────────────────────────────────────────────────────┘
```

## ماژول‌ها

| ماژول | مسیر | مسئولیت |
| --- | --- | --- |
| LayoutEngine | `Core/Keyboard` | ساخت جدول کاراکتر هر چیدمان با `MapVirtualKeyEx` + `ToUnicodeEx`، حالت Shift/Caps، جدول داخلی فارسی استاندارد و US |
| Core Conversion | `Core/Keyboard/LayoutConversion.cs` | تبدیل دوطرفه بر اساس ScanCode و Shift، مدیریت حروف، اعداد، علائم، نویسه‌های عربی هم‌شکل |
| DetectionEngine | `Core/Detection` | تحلیل واژه، امتیازدهی واژه‌های محلی، محافظت از کد/URL/متن ترکیبی |
| Dictionaries | `Core/Dictionaries` | بارگذاری ۲۰٬۰۰۰ واژه فارسی و ۲۰٬۰۰۰ واژه انگلیسی + فهرست فنی، امتیاز فراوانی |
| KeyboardMonitor | `App/Platform/GlobalInputHooks.cs` | `WH_KEYBOARD_LL` و `WH_MOUSE_LL`؛ فقط حافظه، بدون دیسک |
| TypingBuffer | `Core/Buffers/TypingBuffer.cs` | آخرین ۲۵۶ نویسه، مرزهای کلمه/خط، پاک‌سازی در Enter/Tab/کلیک/تغییر پنجره |
| HotkeyManager | `App/Platform/HotkeyManager.cs` | `RegisterHotKey` روی پنجره مخفی، بررسی تعارض |
| TextReplacement | `App/Platform/TextInjectionService.cs` | `SendInput` با `KEYEVENTF_UNICODE` و Backspace، هرگز Enter |
| Selection | `App/Platform/SelectionService.cs` | `TextPattern.GetSelection`، و در صورت نیاز Ctrl+C محافظت‌شده + بازگردانی Clipboard |
| Clipboard | `App/Platform/ClipboardService.cs` | Thread اختصاصی STA، Snapshot/Restore، بررسی SequenceNumber |
| Undo | `App/Services/UndoService.cs` | بازگشت فقط اگر هیچ ورودی فیزیکی جدیدی ثبت نشده باشد |
| AutoFix | `App/KeyFixController.cs` + `Core/Detection` | Debounce بعد از توقف تایپ، Alert/Suggest/Auto |
| Settings | `Core/Settings` + `App/Services/SettingsService.cs` | JSON محلی، مهاجرت/اعتبارسنجی، Hotkey parsing |
| TrayApplication | `App/Services/TrayService.cs` | NotifyIcon، منوی فارسی RTL |
| UI | `App/UI` | WPF RTL، پنجره اصلی، تنظیمات، تست، Toast پیشنهاد |

## تبدیل چیدمان

### چرا ToUnicodeEx؟

چیدمان واقعی ویندوز ممکن است نسخه‌های مختلف فارسی (استاندارد/قدیمی) یا تغییرات سفارشی داشته باشد. KeyFix در زمان اجرا:

1. `GetKeyboardLayoutList` را صدا می‌زند.
2. برای هر HKL، در ScanCodeهای استاندارد و با `MapVirtualKeyEx(MAPVK_VSC_TO_VK_EX)`، کاراکتر خروجی را با `ToUnicodeEx` در حالت‌های بدون Shift، Shift، Caps و Shift+Caps می‌سازد. Dead keyها flush می‌شوند.
3. یک جدول تغییرناپذیر (`KeyboardLayout`) می‌سازد. هیچ‌کدام از این کارها در مسیر هر کلید انجام نمی‌شود.

اگر چیدمان فارسی نصب نباشد، جدول دقیق فارسی استاندارد (تأییدشده با `ToUnicodeEx` روی ویندوز) و US به‌عنوان fallback استفاده می‌شود.

### تبدیل

`LayoutPair` فقط جایگاه فیزیکی را عوض می‌کند:

- حروف فارسی ↔ لاتین (شامل حالت Shift و حروف بزرگ)
- نویسه‌های عربی هم‌شکل (`ي`/`ك` و ...) نرمال می‌شوند
- اعداد فارسی/عربی ↔ لاتین (در تبدیل فارسی به انگلیسی)
- `[`، `]`، `\` که در چیدمان فارسی به `ج`، `چ`، `پ` می‌رسند، در جهت انگلیسی→فارسی نقش حرف می‌گیرند
- `;`، `'` اگر کنار حروف باشند به `ک`/`گ` تبدیل می‌شوند؛ وگرنه علائم باقی می‌مانند
- `,` برای محافظت از علائم نگارشی متن انگلیسی/فارسی، فقط وقتی ادامه یک واژه باشد به `و` تبدیل می‌شود
- `.` و `/` و پرانتزها حفظ می‌شوند؛ `؟`,`،`,`؛` به معادل انگلیسی و برعکس نگاشت می‌شوند
- ZWNJ، فاصله‌ها و خطوط جدید حفظ می‌شوند

این سیاست عمداً محافظه‌کارانه است تا کد، مسیرها و آدرس‌ها خراب نشوند. جزئیات در [LIMITATIONS](LIMITATIONS.fa.md).

### تشخیص جهت

`DirectionDetector` بر اساس نسبت حروف فارسی/لاتین تصمیم می‌گیرد. متن ترکیبی (هر دو خط با حداقل ۲ حرف) به‌صورت خودکار تبدیل نمی‌شود؛ میانبرهای Force برای تصمیم دستی وجود دارند.

## بافر تایپ

Hook صفحه‌کلید در هر `WM_KEYDOWN`:

1. پنجره فعال و PID را می‌گیرد؛ اگر KeyFix یا برنامه مستثنا بود بافر پاک می‌شود.
2. اگر فیلد رمز باشد، هیچ نویسه‌ای ثبت نمی‌شود.
3. با HKL فعال و ScanCode/Shift/Caps، کاراکتر را از جدول چیدمان می‌گیرد.
4. Backspace/Enter/Tab/Escape/کلیدهای جهت‌دار/Delete و Paste بافر را مدیریت/پاک می‌کنند.
5. فقط ۲۵۶ نویسه نگه داشته می‌شود و هیچ نوشتن دیسکی وجود ندارد.

در ترمینال‌ها (`ConsoleWindowClass`، `CASCADIA_HOSTING_WINDOW_CLASS`، WindowsTerminal/conhost) هنگام اصلاح بدون انتخاب، کل **خط** استفاده می‌شود. در VS Code و ترمینال داخلی آن، چون پنجره با ادیتور یکسان است، تنظیم «آخرین خط» را انتخاب کنید.

## اصلاح

### انتخاب متن

1. `AutomationElement.FocusedElement` بررسی می‌شود (رمز؟).
2. `TextPattern.GetSelection()` بدون دست‌زدن به Clipboard.
3. اگر UIA موجود نبود و بافر خالی بود، Clipboard Snapshot گرفته می‌شود، `Ctrl+C` تزریق و تغییر `GetClipboardSequenceNumber` بررسی می‌شود. ترمینال‌ها و Explorer از این مسیر مستثنا هستند.
4. قبل از هر تزریق، رها شدن Ctrl/Alt/Shift صبر می‌شود تا `Ctrl+Alt+C` ناخواسته رخ ندهد.

### جایگزینی

- پیش‌فرض: `SendInput` با `KEYEVENTF_UNICODE` و Backspace. انتخاب در اکثر کنترل‌های متنی با تایپ جایگزین می‌شود.
- گزینه Clipboard+Paste برای برنامه‌هایی که تایپ یونیکد را نمی‌پذیرند. Clipboard قبلی پس از Paste بازگردانی می‌شود و SequenceNumber مانع بازنویسی کپی جدید کاربر می‌شود.
- هیچ‌گاه `Enter` ارسال نمی‌شود. متن چندخطی رد می‌شود.
- پس از اصلاح، در صورت فعال بودن، `WM_INPUTLANGCHANGEREQUEST` به پنجره مقصد ارسال می‌شود (نه Win+Space سراسری).

## Undo

`FixRecord` فقط در حافظه نگه داشته می‌شود (Before/After، پنجره، PID، InputSequence، زمان). Undo وقتی انجام می‌شود که:

- پنجره فعال همان پنجره باشد،
- هیچ ورودی فیزیکی جدیدی بعد از اصلاح ثبت نشده باشد (`InputSequence`)،
- بافر با After هم‌خوان باشد (برای اصلاح بافر)،
- زمان از حد تنظیم‌شده نگذشته باشد.

بنابراین متن جدید کاربر حذف نمی‌شود. Backspace فوری فقط برای اصلاح خودکار (تا ۳ ثانیه) به‌عنوان Undo تعبیر می‌شود و اگر ورودی جدیدی آمده باشد، غیرفعال است.

## تشخیص خودکار

`AutoFixAnalyzer` فقط وقتی پیشنهاد می‌دهد که:

- زبان چیدمان فعال با خط متن هم‌خوان باشد،
- واژه در زبان فعلی ناشناخته و واژه تبدیل‌شده در زبان دیگر شناخته‌شده باشد،
- واژه حداقل ۳ حرف باشد و شامل رقم/کد/URL/نویسه ترکیبی/آپستروف مشکوک نباشد،
- در فهرست فنی یا Ignore Words نباشد.

امتیاز واژه بر اساس Log فراوانی محلی است. حالت‌ها:

- **Alert Only:** فقط Balloon هشدار.
- **Suggest:** Toast غیرفعال‌کننده Focus با Original/Corrected و دکمه اصلاح.
- **Auto Fix:** فقط اگر Confidence از آستانه تنظیم‌شده بیشتر باشد؛ ثمربخش‌ترین حالت برای واژه‌های کوتاه نیست و به‌صورت پیش‌فرض خاموش است.

## Privacy و امنیت

- هیچ `HttpClient`، Socket یا ارسال داده وجود ندارد.
- Hook در حالت خاموش به‌طور کامل برداشته می‌شود (`UnhookWindowsHookEx`).
- برنامه مستثنا و فیلد رمز، هیچ بافری ندارند.
- Clipboard در Thread اختصاصی STA با Retry و بدون لاگ محتوا.
- فایل تنظیمات فقط شامل تنظیمات است: `%APPDATA%\KeyFix\settings.json`.
- لاگ: `%APPDATA%\KeyFix\logs\keyfix.log`؛ فقط وضعیت/خطا، حداکثر ۵۱۲KB با چرخش.

## Threading

- UI/Controller/Hook/Hotkey روی Dispatcher اصلی WPF.
- Clipboard یک Thread STA مستقل با صف.
- Dictionary loading در ThreadPool (فقط وقتی Auto غیرخاموش است).
- UIAutomation در مسیر کاربر (Hotkey/Auto) و در صورت لزوم؛ در Hook مسیر سبک `GetGUIThreadInfo` + `ES_PASSWORD` استفاده می‌شود.

## Single instance و بازیابی

- Mutex `Local\KeyFix.SingleInstance.v1`؛ نمونه دوم فقط پنجره اصلی را باز می‌کند و خارج می‌شود.
- AbandonedMutex پس از Crash به‌عنوان مالکیت جدید پذیرفته می‌شود.
- خطاهای Dispatcher/Domain/Task لاگ می‌شوند و برنامه در صورت امکان زنده می‌ماند.
- «راه‌اندازی مجدد به‌عنوان مدیر» با Event هماهنگ‌سازی و تحویل Mutex انجام می‌شود.

## مسیرهای مهم کد

```text
src/KeyFix.Core/Keyboard/WindowsLayoutProvider.cs   ساخت جدول چیدمان
src/KeyFix.Core/Keyboard/LayoutConversion.cs        تبدیل + تشخیص جهت
src/KeyFix.Core/Detection/AutoFixAnalyzer.cs        تشخیص محافظه‌کارانه
src/KeyFix.Core/Buffers/TypingBuffer.cs             بافر حافظه‌ای
src/KeyFix.App/KeyFixController.cs                  Orchestrator
src/KeyFix.App/Services/FixService.cs               انتخاب/جایگزینی/Undo record
src/KeyFix.App/Platform/SelectionService.cs         UIA + Clipboard fallback
src/KeyFix.App/Platform/ClipboardService.cs         Snapshot/Restore
src/KeyFix.App/Platform/GlobalInputHooks.cs         Keyboard/Mouse hook
src/KeyFix.App/UI/                                  WPF RTL
```
