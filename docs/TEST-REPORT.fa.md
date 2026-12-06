# گزارش تست KeyFix 1.0.0

تاریخ: ۱۴ آذر ۱۴۰۵ / 2026-12-05

## محیط تست

| مورد | مقدار |
| --- | --- |
| ویندوز | Windows 11 build 10.0.26300.9974 (x64) |
| .NET SDK | 10.0.100 |
| .NET Desktop Runtime | 8.0.34 (برنامه target: net8.0-windows) |
| معماری | x64 |
| Inno Setup | 6.7.3 |
| صفحه نمایش | 1800×1000 (برای تصاویر) |
| چیدمان‌های نصب‌شده | فارسی استاندارد (0x00000429)، English US (0x00000409) |

> Windows 10 به‌صورت فیزیکی در دسترس نبود. برنامه برای Windows 10 1809+ و Windows 11 target شده و فقط از APIهای موجود در هر دو استفاده می‌کند؛ اما تست واقعی روی Windows 10 انجام نشده است.

## ۱) تست‌های خودکار

فرمان:

```powershell
dotnet test tests\KeyFix.Tests\KeyFix.Tests.csproj
```

نتیجه:

```text
Passed! - Failed: 0, Passed: 80, Skipped: 0, Total: 80, Duration: 118 ms
```

| دسته | تعداد | نمونه پوشش |
| --- | --- | --- |
| تبدیل چیدمان | ~۲۵ | `sghl→سلام`، `اثممخ→hello`، `ipconfig /all`، حروف بزرگ، نویسه‌های عربی هم‌شکل، علائم، اعداد، round-trip |
| تشخیص خودکار | ~۲۰ | واژه معتبر، واژه ناشناخته، URL/ایمیل/کد، متن ترکیبی، نادیده‌گرفتن واژه، آستانه، dictionary |
| بافر تایپ | ۱۱ | کلمه/خط، suffix، backspace، تغییر context، stale segment، محدودیت طول |
| میانبرها | ۱۳ | parse/format، modifierها، F-key، ترکیب رزرو‌شده، invalid |
| تنظیمات | ~۱۰ | defaults، normalize، clone، excluded process، JSON round-trip |
| Windows real layouts | ۱ | مقایسه جدول داخلی با `ToUnicodeEx` واقعی + وجود Space در جدول |
| سایر | ~ | DirectionDetector، service facade |

تست‌های واقعی چیدمان هنگام نبود چیدمان فارسی/انگلیسی روی ماشین، به‌صورت مشروط Skip می‌شوند و جدول داخلی همچنان تست می‌شود.

## ۲) تست‌های End-to-End دستی

برای تست خودکار E2E، یک WinForms Target ساده (`tests/manual-target.ps1`) و یک Password Target (`tests/manual-password-target.ps1`) ساخته شد. ورودی کلید با `SendInput`/`keybd_event` شبیه‌سازی شد و برای عبور از فیلتر امنیتی «نادیده‌گرفتن ورودی تزریقی»، متغیر تشخیصی `KEYFIX_ACCEPT_INJECTED_INPUT=1` فقط هنگام اجرای تست فعال شد.

> در استفاده عادی، KeyFix ورودی تزریقی برنامه‌های دیگر را نادیده می‌گیرد. این تست‌ها تمام مسیر واقعی Hook، بافر، Hotkey، UIA/Clipboard، SendInput و Layout Switch را اجرا می‌کنند، اما «تایپ فیزیکی انسان» نیستند.

### T1 — اصلاح متن انتخاب‌شده

- Target: WinForms TextBox با متن `sghl` و انتخاب کامل.
- عملیات: `Ctrl+Alt+Space`.
- نتیجه: متن به `سلام` تبدیل شد (کدهای U+0633 U+0644 U+0627 U+0645).
- وضعیت: ✅

### T2 — اصلاح آخرین کلمه بدون انتخاب (Buffer)

- Target: TextBox خالی، تایپ فیزیکی شبیه‌سازی‌شده `sghl` + Space.
- عملیات: `Ctrl+Alt+Space`.
- نتیجه: `سلام ` (سلام + فاصله حفظ‌شده) — بدون باقی‌ماندن حرف/فاصله اضافه.
- وضعیت: ✅

### T3 — اصلاح یک جمله/خط

- تنظیم: LastTextUnit = Line.
- تایپ: `sghl ]x,vd ` (معادل فیزیکی «سلام چطوری»).
- عملیات: `Ctrl+Alt+Space`.
- نتیجه: `سلام چطوری ` — تأیید شد که Space و «چ» (کلید `]`) و «و» (کلید `,`) درست بازسازی می‌شوند.
- وضعیت: ✅

### T4 — CMD و دستور کامل

- محیط: `cmd.exe` روی `D:\Project\private\KeyFix>`.
- چیدمان: فارسی استاندارد.
- تایپ فیزیکی: `i p c o n f i g Space / a l l Space` → خروجی `هحزخدبهل /شمم`.
- عملیات: `Ctrl+Alt+Space`.
- نتیجه: خط به `ipconfig /all` اصلاح شد.
- تأیید عدم ارسال Enter: هیچ دستوری اجرا نشد تا در مرحله بعد خود تست، Enter ارسال شد.
- پس از Enter: خروجی کامل `ipconfig /all` (آداپتورهای شبکه) نمایش داده شد.
- وضعیت: ✅

### T5 — حفظ Clipboard

- تنظیم: SelectionReplacement = ClipboardPaste، RestoreClipboard = true.
- Clipboard قبل: `KEEP-CLIPBOARD`.
- Target: `sghl` انتخاب‌شده.
- عملیات: `Ctrl+Alt+Space`.
- نتیجه Target: `سلام`.
- نتیجه Clipboard بعد از ۲ ثانیه: `KEEP-CLIPBOARD`.
- وضعیت: ✅

### T6 — فیلد رمز عبور

- Target: TextBox با `UseSystemPasswordChar=true` و متن انتخاب‌شده `Secret123`.
- عملیات: `Ctrl+Alt+Space`.
- نتیجه: متن بدون تغییر ماند `Secret123`.
- وضعیت: ✅

### T7 — Undo

- پس از T1 (متن `سلام`)، عملیات: `Ctrl+Alt+Z`.
- نتیجه: Target به `sghl` برگشت.
- منطق ایمنی: اگر ورودی جدیدی بعد از اصلاح ثبت شود، Undo رد می‌شود (تست واحد منطق InputSequence + بازبینی کد).
- وضعیت: ✅ (Undo معمولی)

### T8 — اصلاح خودکار

- تنظیم: AutoFixMode = AutoFix، آستانه = 0.85، LastTextUnit = Word.
- تایپ: `sghl ` با چیدمان English US؛ بدون زدن هیچ میانبر.
- نتیجه پس از ~۲ ثانیه: `سلام ` (کدهای U+0633...).
- وضعیت: ✅

### T9 — عدم آسیب به متن معتبر

- در همان حالت AutoFix، تایپ `hello `.
- نتیجه: `hello ` بدون تغییر.
- وضعیت: ✅

### T10 — Single Instance

- یک نمونه در Tray فعال؛ اجرای دوباره `KeyFix.exe`.
- نتیجه: نمونه دوم بلافاصله خارج شد؛ تعداد Process = ۱؛ پنجره اصلی نمونه اول نمایش داده شد.
- وضعیت: ✅

### T11 — ذخیره تنظیمات و ثبت مجدد میانبرها

- پنجره Settings از طریق UI Automation باز شد.
- تغییرات بدون خطا ذخیره شد؛ پنجره بسته شد؛ میانبرها دوباره ثبت شدند.
- تست تعارض Hotkey در سطح `HotkeyManager`/`HotkeyGesture` (۸۰ تست) پوشش داده شده است.
- وضعیت: ✅

### T12 — پیشنهاد اصلاح (Suggest)

- تنظیم: AutoFixMode = Suggest.
- تایپ `sghl ` در Target.
- نتیجه: Toast پایین-راست با «پیشنهاد اصلاح»، Original = `sghl`، Corrected = `سلام`، اطمینان ۹۴٪ نمایش داده شد؛ بدون گرفتن Focus.
- دکمه «اصلاح کن» از طریق UI Automation Invoke شد؛ Toast بسته شد و Target به `سلام` تبدیل شد.
- مسیر Apply همان `FixService.ApplySuggestionAsync` است که در T8 (AutoFix) نیز تست شد.
- وضعیت: ✅

### T13 — نصب، اجرا و حذف کامل (Installer)

- نصب Silent:
  `KeyFix-Setup-1.0.0.exe /VERYSILENT /TASKS="autostart" /DIR="<temp>"`
  - Exit Code = 0
  - فایل‌ها و مستندات و `unins000.exe` نصب شدند.
  - کلید `HKCU\...\Run\KeyFix` با مسیر نصب و آرگومان `--autostart` ثبت شد.
- اجرای نسخه نصب‌شده: پنجره اصلی باز شد؛ Private ≈ ۵۶MB.
- حذف در حالی که برنامه در Tray/پنجره فعال بود:
  - Uninstaller نسخه اولیه به‌علت قفل بودن exe آن را باقی می‌گذاشت.
  - `StopKeyFix` (taskkill امن قبل از uninstall/install) اضافه شد.
  - پس از اصلاح: Uninstall Exit Code = 0، برنامه بسته شد، پوشه نصب کامل حذف شد، کلید Run حذف شد و `%APPDATA%\KeyFix` نیز (در حالت Silent) پاک شد.
- نتیجه نهایی: ✅

### T14 — خروجی نهایی

- Publish بدون Compression:
  - `artifacts\publish\KeyFix.exe` = **146,515,401 bytes**
  - Self-contained، Single-file، win-x64
- نصب‌کننده: `KeyFix-Setup-1.0.0.exe` ≈ **45.6 MB**
- Portable ZIP: ≈ **58.3 MB**
- حافظه (Tray-only، Auto خاموش):
  - Private Working Set ≈ **56 MB**
  - Working Set ≈ **134 MB** (شامل صفحات مشترک WPF/.NET)
- Publish با Compression:
  - حجم کمتر اما Private ≈ **130 MB** → رد شد؛ گزینه نهایی بدون Compression است.
- وضعیت: ✅ (با محدودیت حافظه مستندشده)

## ۳) مشکلاتی که در جریان تست پیدا و اصلاح شد

1. **Space در بافر ثبت نمی‌شد**: `ScanCodes` جدول چیدمان 0x39 را نداشت؛ اصلاح شد و تست T2/T3 دوباره پاس شد.
2. **حرف بزرگ H به ا вместо آ نگاشت می‌شد**: در ساخت Map ابتدا CapsLock اعمال می‌شد؛ اکنون Shift اولویت دارد.
3. **ک/گ/چ/ج/پ روی کلیدهای علائم**: نگاشت فیزیکی با حفظ ایمنی کد/متن اضافه شد.
4. **ترمینال اشتباه‌شناسی**: PowerShell میزبان WinForms به‌عنوان ترمینال دیده می‌شد؛ تشخیص بر اساس Window Class + Process Host اصلاح شد.
5. **ComboBox تنظیمات نام شیء را نشان می‌داد**: `ToString` گزینه‌ها اضافه شد.
6. **دکمه بستن در RTL روی عنوان می‌افتاد**: Grid سه‌ستونه و FlowDirection اصلاح شد.
7. **احتمال تداخل Ctrl/Alt هنگام Ctrl+C انتخاب**: قبل از هر تزریق، رها شدن Modifierها صبر می‌شود.
8. **Toast پیشنهاد زیر Taskbar می‌افتاد**: محاسبه مجدد موقعیت پس از Layout اضافه شد.
9. **مصرف حافظه Single-file فشرده**: Compression غیرفعال شد و تفاوت اندازه/حافظه مستند شد.
10. **کش تشخیص رمز**: با تغییر Focus/کلیک/Tab باطل می‌شود.
11. **حذف ناقص نصب‌کننده وقتی برنامه در Tray بود**: حذف‌کننده اکنون با `taskkill` امن برنامه را قبل از حذف می‌بندد؛ تست نصب/اجرا/حذف کامل پاس شد.
12. **مسیر InfoBeforeFile در Inno**: مسیر نسبی اشتباه بود و اصلاح شد.

## ۴) تست‌های انجام‌نشده / باقی‌مانده

این موارد باید در دوره QA بعدی با کاربر واقعی و چند برنامه واقعی انجام شوند:

- Windows 10 فیزیکی و نسخه‌های قدیمی‌تر 1809/21H2
- Windows Terminal و PowerShell 7 و ConPTY
- ترمینال داخلی VS Code
- Chrome/Edge/Firefox و Word/Excel/Telegram/WhatsApp
- برنامه‌های Administrator/UAC و Relaunch Elevated
- IME و کیبوردهای غیرفارسی
- چند مانیتور/مقیاس DPI مختلف
- تست طولانی‌مدت (نشت حافظه، هزاران اصلاح، تغییر مکرر Hotkey)
- Code Signing / SmartScreen / آنتی‌ویروس
- ARM64

## ۵) جمع‌بندی

- مسیرهای حیاتی (تبدیل، بافر، میانبر، انتخاب، جایگزینی، Clipboard، Undo، AutoFix، CMD، رمز، Single Instance) در محیط واقعی ویندوز اجرا و تأیید شدند.
- هیچ خطای بلاک‌کننده‌ای در تست‌های انجام‌شده باقی نماند.
- محدودیت‌های شناخته‌شده در `docs/LIMITATIONS.fa.md` مستند شده‌اند.
- برای انتشار عمومی، تست گسترده روی برنامه‌های هدف و Windows 10 و امضای دیجیتال توصیه می‌شود.
