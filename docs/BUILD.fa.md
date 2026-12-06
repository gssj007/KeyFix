# راهنمای Build و انتشار KeyFix

## پیش‌نیازها

- Windows 10/11 x64
- .NET SDK 8.0 یا جدیدتر (SDK 10 نیز تست شده)
- PowerShell 5.1 یا PowerShell 7
- Inno Setup 6 (برای ساخت Setup)
  - در تست، نسخه 6.7.3 از winget نصب شد:
    `winget install JRSoftware.InnoSetup`
- اختیاری: ImageMagick (برای آیکون‌ها لازم نیست؛ اسکریپت از System.Drawing استفاده می‌کند)

بررسی:

```powershell
dotnet --version
dotnet --list-sdks
Get-ChildItem "C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
Get-ChildItem "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
```

## ساختار پروژه

```text
KeyFix.sln
src/
  KeyFix.Core/            موتور تبدیل، تشخیص، دیکشنری، بافر، Hotkey/تنظیمات
  KeyFix.App/             WPF Tray App، Hook، UIA، Clipboard، UI
tests/
  KeyFix.Tests/           ۸۰ تست xUnit
  manual-target.ps1       Target تست E2E
  manual-password-target.ps1
installer/KeyFix.iss      اسکریپت Inno Setup
assets/                   لوگو، آیکون، مجوزها، اسکریپت ساخت آیکون
licenses/                 مجوز فونت و داده
docs/                     مستندات فارسی
build.ps1                 اسکریپت build یک‌مرحله‌ای
artifacts/                خروجی‌ها (در gitignore)
```

## ساخت سریع

```powershell
.\build.ps1
```

مراحل اسکریپت:

1. پاک کردن `artifacts`
2. `dotnet restore`
3. `dotnet build -c Release`
4. `dotnet test`
5. `dotnet publish` با تنظیمات:
   - `RuntimeIdentifier=win-x64`
   - `SelfContained=true`
   - `PublishSingleFile=true`
   - `IncludeNativeLibrariesForSelfExtract=true`
   - `EnableCompressionInSingleFile=false`
6. کپی مستندات/مجوزها در پوشه publish
7. ساخت ZIP Portable
8. ساخت Setup با ISCC
9. ساخت `SHA256SUMS.txt`

### چرا Compression غیرفعال است؟

تست حافظه نشان داد نسخه Single-file فشرده در حالت Tray حدود **۱۳۰MB Private** مصرف می‌کند، در حالی که نسخه بدون Compression حدود **۵۶MB** است. بنابراین برای اولویت‌دادن به RAM، Compression غیرفعال شد. حجم exe حدود **۱۴۶MB** است؛ Setup با LZMA2 آن را فشرده می‌کند.

## Build دستی

```powershell
dotnet restore
dotnet test tests\KeyFix.Tests\KeyFix.Tests.csproj -c Release
dotnet publish src\KeyFix.App\KeyFix.App.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=false `
  -o artifacts\publish
```

### انتشار فقط EXE

`artifacts\publish\KeyFix.exe` را می‌توان مستقیم اجرا کرد. تنظیمات در `%APPDATA%\KeyFix` نوشته می‌شود.

### Framework-dependent (حجم کم، نیازمند .NET 8)

برای محیط‌های توسعه/سازمانی که .NET 8 Desktop Runtime نصب است:

```powershell
dotnet publish src\KeyFix.App\KeyFix.App.csproj `
  -c Release -r win-x64 --self-contained false `
  -p:PublishSingleFile=true `
  -o artifacts\publish-fdd
```

این حالت خروجی کوچک‌تری دارد اما برخلاف نیازمندی پروژه، به Runtime نصب‌شده وابسته است.

## ساخت نصب‌کننده

```powershell
$iscc = "C:\Users\<user>\AppData\Local\Programs\Inno Setup 6\ISCC.exe"
& $iscc "/DMyAppVersion=1.0.0" "installer\KeyFix.iss"
```

خروجی: `artifacts\KeyFix-Setup-1.0.0.exe`

اسکریپت `build.ps1` مسیر استاندارد نصب Inno را خودکار پیدا می‌کند.

## تست‌ها

```powershell
dotnet test tests\KeyFix.Tests\KeyFix.Tests.csproj -c Release
```

تست‌ها به چیدمان‌های نصب‌شده ویندوز وابسته نیستند؛ برای مقایسه واقعی، اگر فارسی/انگلیسی نصب باشد یک تست integration هم اجرا می‌شود.

### تست E2E دستی

فایل `tests/manual-target.ps1` را در یک PowerShell دیگر اجرا کنید و متن را در TextBox آن تایپ/انتخاب کنید. سپس میانبر KeyFix را بزنید.

برای خودکارسازی، KeyFix فقط در صورت تنظیم متغیر محیطی زیر ورودی تزریقی را می‌پذیرد (برای تست، نه استفاده عادی):

```powershell
$env:KEYFIX_ACCEPT_INJECTED_INPUT = "1"
Start-Process .\artifacts\publish\KeyFix.exe
Remove-Item Env:KEYFIX_ACCEPT_INJECTED_INPUT
```

گزارش کامل: [TEST-REPORT.fa.md](TEST-REPORT.fa.md)

## آیکون و لوگو

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File assets\make-icon.ps1
```

خروجی:

- `src/KeyFix.App/Assets/app.ico`
- `assets/logo-512.png`
- `assets/logo-128.png`

آیکون به عنوان `ApplicationIcon` در csproj ثبت شده و Tray از آیکون exe استفاده می‌کند.

## فونت

فونت Vazirmatn تحت OFL 1.1 در `src/KeyFix.App/Resources/Fonts` قرار دارد و به‌صورت WPF Resource embed می‌شود. برای تغییر:

1. فایل‌های TTF را جایگزین کنید.
2. `UI/Theme.xaml` مقدار `AppFont` را بررسی کنید:
   `pack://application:,,,/KeyFix;component/Resources/Fonts/#Vazirmatn`
3. مجوز جدید را در `THIRD-PARTY-NOTICES.md`/`licenses` به‌روز کنید.

## دیکشنری

فایل‌های `src/KeyFix.Core/Resources/fa_20k.txt` و `en_20k.txt` با فرمت `word count` هستند و به‌صورت EmbeddedResource در Core قرار می‌گیرند. مبنای داده:

- FrequencyWords (MIT): https://github.com/hermitdave/FrequencyWords
- فیلتر KeyFix: ۲۰٬۰۰۰ ورودی اول هر زبان، حذف تکراری‌ها/نمادها، lowercase برای انگلیسی.

برای به‌روزرسانی، فایل کامل `content/2018/fa/fa_50k.txt` و `en_50k.txt` را بگیرید، top-N را فیلتر کنید (طول ۲..۲۴، حروف مجاز) و جایگزین کنید. سپس تست‌ها را اجرا کنید.

فهرست فنی `tech_terms.txt` دستی نگهداری می‌شود؛ هر واژه در یک خط.

## Versioning

نسخه در دو جا نگهداری می‌شود:

- `src/KeyFix.App/KeyFix.App.csproj`: `<Version>1.0.0</Version>`, FileVersion, AssemblyVersion
- هنگام Build: `/DMyAppVersion=1.0.0` برای Inno

برای نسخه جدید، هر دو را به‌روزرسانی و `CHANGELOG.md` را ویرایش کنید.

## مجوز Inno Setup

نسخه Inno Setup 6.7.3 هنگام کامپایل پیام **Non-commercial use only** نمایش می‌دهد. این Build برای استفاده غیرتجاری/متن‌باز ارائه شده است. برای توزیع تجاری، لایسنس تجاری Inno Setup را تهیه کنید یا نصب‌کننده را با ابزار مجاز دیگری بسازید.

## امضای دیجیتال (توصیه‌شده برای انتشار عمومی)

Build فعلی unsigned است. برای Sign کردن:

```powershell
signtool sign /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 /a artifacts\publish\KeyFix.exe
signtool sign /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 /a artifacts\KeyFix-Setup-1.0.0.exe
```

سپس دوباره Setup را با فایل sign‌شده بسازید (Inno گزینه `SignTool` هم دارد).

## بررسی خروجی

```powershell
Get-Item artifacts\publish\KeyFix.exe, artifacts\KeyFix-Setup-1.0.0.exe | Select-Object Name,Length
Get-Content artifacts\SHA256SUMS.txt
```

تست Smoke:

```powershell
Start-Process .\artifacts\publish\KeyFix.exe -ArgumentList '--show'
Get-Process KeyFix | Select-Object Id,WorkingSet64,PrivateMemorySize64
```

## عیب‌یابی Build

| مشکل | راه‌حل |
| --- | --- |
| UIAutomationClient resolve warning | در csproj از Referenceهای دستی استفاده نکنید؛ WPF SDK آن را فراهم می‌کند. |
| XAML FontFamily پیدا نمی‌شود | AssemblyName باید `KeyFix` باشد و TTF به‌صورت Resource. |
| Setup ساخته نمی‌شود | مسیر ISCC را چک کنید یا `-SkipInstaller` بزنید. |
| Single-file اجرا نمی‌شود | `IncludeNativeLibrariesForSelfExtract=true` و win-x64 را حفظ کنید. |
| حافظه زیاد | Compression را false نگه دارید (پیش‌فرض build.ps1). |
| خطای Inno در حذف حافظه | تنظیمات در `%APPDATA%` است؛ Uninstaller با Code آن را حذف می‌کند. |

## انتشار

- `artifacts\KeyFix-Setup-1.0.0.exe` (پیشنهادی برای کاربران)
- `artifacts\KeyFix-1.0.0-portable.zip`
- `artifacts\SHA256SUMS.txt`
- مستندات فارسی از `docs/`

هیچ‌کدام از خروجی‌ها در زمان اجرا نیاز به اینترنت ندارند.
