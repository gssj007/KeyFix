# تست‌های End-to-End

این پوشه شامل تست‌های خودکار xUnit (`KeyFix.Tests`) و ابزارهای تست دستی/E2E است.

## تست‌های خودکار

```powershell
dotnet test tests\KeyFix.Tests\KeyFix.Tests.csproj
```

۸۰ تست در حالت فعلی: تبدیل، تشخیص، دیکشنری، بافر، Hotkey، تنظیمات.

## تست دستی سریع

1. KeyFix را اجرا کنید.
2. پنجره `manual-target.ps1` را در یک PowerShell دیگر باز کنید:

```powershell
powershell -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\manual-target.ps1
```

3. در TextBox آن متن اشتباه را تایپ/انتخاب کنید.
4. میانبر `Ctrl+Alt+Space` را بزنید.
5. متن نتیجه را ببینید. یک فایل خروجی در `%TEMP%\keyfix-target-out.txt` نوشته می‌شود.

برای تست رمز عبور:

```powershell
powershell -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\manual-password-target.ps1
```

فیلد باید `Secret123` باقی بماند و هیچ Balloon «متن اصلاح شد» نمایش داده نشود.

## تست خودکار ورودی تزریقی (فقط Diagnostics)

KeyFix به‌طور پیش‌فرض ورودی تزریقی (`LLKHF_INJECTED`) را نادیده می‌گیرد. برای شبیه‌سازی تایپ در تست، متغیر محیطی زیر را فقط هنگام اجرای تست فعال کنید:

```powershell
$env:KEYFIX_ACCEPT_INJECTED_INPUT = "1"
Start-Process .\artifacts\publish\KeyFix.exe
Remove-Item Env:KEYFIX_ACCEPT_INJECTED_INPUT
```

سپس می‌توانید با `tests/send-hotkey.ps1` میانبر بفرستید:

```powershell
.\tests\send-hotkey.ps1 -Action smart
```

> این گزینه در استفاده عادی فعال نیست؛ برای امنیت، ورودی برنامه‌های دیگر در بافر ثبت نمی‌شود.

## تست ترمینال

1. KeyFix را با متغیر تست بالا اجرا کنید.
2. `cmd.exe` را باز کنید و چیدمان را فارسی کنید.
3. کلیدهای `i p c o n f i g Space / a l l` را بزنید (خروجی: `هحزخدبهل /شمم`).
4. `Ctrl+Alt+Space` بزنید؛ باید `ipconfig /all` شود و هیچ دستوری اجرا نشود.
5. خودتان Enter بزنید تا خروجی ipconfig را ببینید.

## گزارش کامل

نتیجه تست‌های انجام‌شده در `docs/TEST-REPORT.fa.md` آمده است.
