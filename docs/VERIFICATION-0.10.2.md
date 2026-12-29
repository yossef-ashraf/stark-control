# نتائج التحقق من Stark Control 0.10.2

تاريخ التشغيل 29 ديسمبر 2026 على Windows x64. هذه نسخة تجريبية محلية غير موقعة. [سجل المهام](AUDIT-TASKS.md) يربط كل بند بالتقرير الأصلي. التقرير وملف tests/result.txt يوثّقان حالة أقدم. علامة الإغلاق تعني تنفيذ الإصلاح ومراجعته بالأسلوب المدوّن، وقد تكون المراجعة بالكود أو بمحاكاة عندما يتطلب التشغيل تغيير إعدادات الجهاز.

## نتائج التشغيل

| النطاق | النتيجة | حدود التغطية |
| --- | --- | --- |
| بناء Debug ونشر Release | نجحا | بناء Debug بلا أخطاء أو تحذيرات |
| 42 تعريفًا | نجح الاكتشاف وتوليد ملفات Docker | لا يثبت تشغيل كل إطار أو تثبيت اعتماداته |
| PHP وGo و.NET Native | إنشاء محلي وتشغيل ومطابقة الرد وإيقاف | قوالب مستقلة داخل مجلدات مؤقتة |
| Python Native وRuby Native وJava Native وBun وPHP وعينة Node لتشغيل express | بناء Compose ورد HTTP وفحص استبعاد ملف البيئة وإزالة الحاويات | عينة Node تستخدم خادم HTTP بسيطًا لاختبار أمر التشغيل، ولم تثبّت مكتبة Express |
| Docker وMailpit | نجح Redis واتصال SMTP وصندوق البريد | تحقق من حالة Compose بعد إعادة قراءة الإعدادات ومن اختيار منفذ بديل |
| PostgreSQL | تشغيل واستعلام وتصدير واستعادة وإعادة تشغيل وإيقاف | عنقود اختبار منفصل. تحقق هوية MySQL وRedis اعتمد أيضًا على بيانات اصطناعية |
| التوجيه | نجاح اختبارات التعارض والعزل والمشروع ثنائي الخدمات والإيقاف أثناء البدء وإزالة المسار | صحة الخدمة في الواجهة تعتمد على ملكية مستمع TCP. خروج خدمة مطلوبة ينهي المجموعة |
| TLS وDPAPI | نجاح سياسة قبول الشهادة وترحيل المفتاح واختبار إلغاء التسجيل وACL | محاكاة تسجيل الجذر، دون تعديل مخزن الثقة الفعلي |
| Nginx | نجح تحميل ملف webmanifest وحجب الملفات الخاصة | لم تُعد التجربة مع كل خوادم Static |
| WPF | كود الخروج 1 للفشل المتعمد ثم 0 وPASS للوضع العادي | يشمل تغيير اللغة والسمة وفتح اللوحات والتنقل المصغّر. لا يغطي كل نسب تكبير الشاشة أو كل تفاعلات المستخدم |
| حزمة WiX | تطابق الملف التنفيذي بعد استخراج الحزمة | لم يُنفذ التثبيت على جهاز المستخدم |

## البصمات

الملفات داخل dist/candidate-0.10.2. أي توقيع أو إعادة نشر يستلزم إعادة حساب البصمات.

| الملف | SHA-256 |
| --- | --- |
| app/StarkControl.exe | F9BB1C34A8FF6B94B7CFBF41A3BAA69274F0A015D6698E75FBB7B37C2A833A00 |
| StarkControl.msi | 0D538E45253C4DEA3BE5CC973C3E5CF32CD8C3E3108285AECD6CFAD90489CFD1 |

## إعادة تشغيل الاختبارات الموسّعة

استخدم جلسة PowerShell جديدة من جذر المستودع بعد توفير أدوات PHP وGo و.NET وPostgreSQL وDocker Desktop. تحتاج اختبارات الصور إلى مساحة للتنزيل والبناء، وقد تظل الصور في ذاكرة Docker المحلية.

~~~powershell
dotnet build src
if ($LASTEXITCODE) { throw 'Build failed' }
$env:STARK_CHECK_NATIVE='1'
dotnet run --project tests/drivers
if ($LASTEXITCODE) { throw 'Driver checks failed' }
$env:STARK_CHECK_PG='1'
$env:STARK_CHECK_DOCKER='1'
$env:STARK_CHECK_IMAGES='1'
$report = Join-Path $env:TEMP ([guid]::NewGuid().ToString()+'.txt')
$dll = 'src/bin/Debug/net8.0-windows/StarkControl.dll'
dotnet $dll --check (Resolve-Path tests).Path $report
if ($LASTEXITCODE) { throw "Check failed. See $report" }
Get-Content $report
dotnet $dll --check-ui
if ($LASTEXITCODE) { throw 'UI checks failed' }
~~~

## البند المتبقي QA-07

لم تتوفر شهادة توقيع في مخزني المستخدم والجهاز. لم يتوفر Windows Sandbox، ورفض Hyper-V وصول الحساب. اختُبر رفض الحزم غير الموقعة ورفض تشغيل اختبار التثبيت خارج البيئة المعزولة. يظل اختبار النجاح مطلوبًا.

1. وقّع EXE بشهادة الناشر المعتمدة وختم زمني ثم أعد بناء MSI ووقّعه. شغّل installer/Test-Signatures.ps1 مع ‎-Thumbprint‎ لبصمة شهادة الناشر، وأعد فحص تطابق الحمولة.
2. شغّل installer/New-RollbackFixture.ps1 ثم installer/Test-PackageOrder.ps1. نجح فحص الجداول محليًا. أصبحت إزالة الإصدار السابق عند الخطوة 1501 بعد بدء المعاملة عند 1500. حزمة الاختبار وحدها تحتوي على فشل متعمّد عند 6599 قبل إنهاء المعاملة عند 6600. لا توزّع حزمة الاختبار.
3. داخل Windows Sandbox جديد فقط، شغّل installer/Test-Sandbox.ps1 مع ‎-Previous‎ لمسار حزمة 0.10.1 و‎-Candidate‎ لمسار حزمة 0.10.2 و‎-RollbackFixture‎ لمسار dist/rollback-test-only/FAIL-UPGRADE-TEST-ONLY.msi. يتحقق الاختبار من عودة بصمة البرنامج السابق بعد فشل الترقية وبقاء ملف المشاريع التجريبي دون تغيير، ثم يفحص السكربت الإصدار والاختصار والسجل بعد التثبيت والترقية ثم يتحقق من الإزالة. احتفظ بسجلات الاختبار قبل إغلاق البيئة.
