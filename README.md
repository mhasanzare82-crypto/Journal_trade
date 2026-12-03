# Journal Trade — Windows Market Monitor

نسخهٔ اول نرم‌افزار دسکتاپ ویندوز برای دریافت و نمایش قیمت بازار از LBank و BiQuote.

## فناوری
- C# / WPF / .NET 8
- MVVM
- به‌روزرسانی خودکار هر ۶۰ ثانیه
- نصب‌کنندهٔ مستقل Windows x64 (بدون نیاز به نصب جداگانهٔ .NET)

## منابع داده
- LBank: دادهٔ عمومی تیکر بازار
- BiQuote: قیمت نمادهای BTCUSD، ETHUSD، XAUUSD، EURUSD، GBPUSD، US30 و NAS100

## ساخت
Workflow با نام **Build Windows Installer** را از تب Actions اجرا کنید. فایل نصب در بخش Artifacts با نام `JournalTrade-Windows-Setup` قرار می‌گیرد.

> این نسخه فقط نمایش داده‌های بازار است و امکان معامله یا مدیریت حساب ندارد.
