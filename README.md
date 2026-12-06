# KeyFix

Offline Windows keyboard-layout fixer for Persian and English.

Select wrong-layout text and press **Ctrl+Alt+Space**, or simply type and let KeyFix fix the last word/line. Everything runs locally; no network, no telemetry, no permanent keystroke logging.

**Download:** [Latest release](https://github.com/gssj007/KeyFix/releases/latest) — installer (recommended) or portable ZIP.

- Persian ⇄ English conversion by physical Windows key positions
- CMD / PowerShell / Windows Terminal aware (line mode, never sends Enter)
- UIAutomation selection capture + safe Unicode SendInput replacement
- Clipboard preservation, undo safety, password-field protection
- Optional conservative auto-detect (off by default)
- Persian RTL WPF UI, tray app, settings, auto-start
- .NET 8, WPF, Windows 10/11 x64

**Documentation (Persian):** [README.fa.md](README.fa.md) · [Install](docs/INSTALL.fa.md) · [Architecture](docs/ARCHITECTURE.fa.md) · [Limitations](docs/LIMITATIONS.fa.md) · [Test report](docs/TEST-REPORT.fa.md) · [Build](docs/BUILD.fa.md)

---

<div dir="rtl">

## فارسی

**توضیحات:** KeyFix یک ابزار سبک و کاملاً آفلاین برای ویندوز ۱۰ و ۱۱ است که متن تایپ‌شده با چیدمان اشتباه کیبورد را اصلاح می‌کند؛ بدون پاک کردن و تایپ دوباره و بدون ارسال هیچ داده‌ای به اینترنت. کافی است متن اشتباه را انتخاب کنید و `Ctrl+Alt+Space` بزنید تا بر اساس جایگاه فیزیکی کلیدها به چیدمان درست برگردد؛ یا فقط تایپ کنید تا آخرین کلمه/خط اصلاح شود.

```text
sghl              →  سلام
اثممخ             →  hello
هحزخدبهل /شمم     →  ipconfig /all
```

### نصب

**دانلود:** [آخرین نسخه در Releases](https://github.com/gssj007/KeyFix/releases/latest)

- **نیازمندی:** Windows 10 (۱۸۰۹ یا جدیدتر) یا Windows 11 — x64. نیازی به نصب .NET، اینترنت یا حساب کاربری نیست.
- **روش اول (نصب‌کننده):** فایل `KeyFix-Setup-1.0.0.exe` را (از خروجی `artifacts\` یا صفحه **Releases**) اجرا کنید. نصب برای کاربر جاری انجام می‌شود و به Administrator نیاز ندارد. اگر SmartScreen پیام داد، از **More info → Run anyway** ادامه دهید (فایل فعلاً امضای Code Signing ندارد).
- **روش دوم (Portable):** فایل `KeyFix-1.0.0-portable.zip` را استخراج کنید و `KeyFix.exe` را مستقیم اجرا کنید.
- **روش سوم (ساخت از سورس):** با نصب [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0):

  ```powershell
  git clone https://github.com/gssj007/KeyFix.git
  cd KeyFix
  .\build.ps1
  ```

  خروجی در `artifacts\` ساخته می‌شود (`KeyFix.exe`، نصب‌کننده و نسخه Portable).

### اجرا

1. پس از نصب، KeyFix در **System Tray** (کنار ساعت) اجرا می‌شود و پنجره اصلی یک بار نمایش داده می‌شود.
2. متن اشتباه را انتخاب کنید، یا فقط تایپ کنید، و یکی از میانبرهای پیش‌فرض را بزنید:

   | عملکرد | میانبر |
   | --- | --- |
   | اصلاح هوشمند (تشخیص خودکار جهت) | `Ctrl + Alt + Space` |
   | تبدیل اجباری به فارسی | `Ctrl + Alt + F` |
   | تبدیل اجباری به انگلیسی | `Ctrl + Alt + E` |
   | بازگردانی آخرین اصلاح | `Ctrl + Alt + Z` |

3. برای تنظیم میانبرها، اجرای خودکار هنگام ورود به ویندوز، برنامه‌های مستثنا و حالت تشخیص خودکار، از منوی Tray → **تنظیمات** استفاده کنید. تنظیمات در `%APPDATA%\KeyFix\settings.json` ذخیره می‌شود.

> همه میانبرها قابل تغییرند. در CMD، PowerShell و Windows Terminal آخرین خط اصلاح می‌شود و هرگز `Enter` به‌صورت ناخواسته ارسال نمی‌شود.

راهنمای کامل نصب، عیب‌یابی و حذف: [docs/INSTALL.fa.md](docs/INSTALL.fa.md)

</div>

**Build:**

```powershell
.\build.ps1
```

**Test:**

```powershell
dotnet test tests\KeyFix.Tests\KeyFix.Tests.csproj
```

**License:** MIT for the application code. Third-party data/font notices are in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

KeyFix is an independent implementation and is not affiliated with any other project using the same name. No code was copied from the reviewed prior-art projects.
