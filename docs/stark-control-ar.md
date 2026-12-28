# تقرير Stark Control 0.8.0 على Windows x64

هذه نسخة معاينة اختُبرت في 28 ديسمبر 2026. اجتاز 42 تعريفًا فحص الاكتشاف بملفات نموذجية أو قوالب. اختبرت استجابة HTTP فعلية عبر Runner على 21 نوع تطبيق. لا تثبت هذه النتيجة اكتمال دورة الإنشاء والنشر أو جميع أوامر كل إطار.

## التسليم والنقل

- مجلد التطوير الجديد هو مجلد المستودع `stark-control`. شغّلت `dist\app\StarkControl.exe` وتحققت من عنوان النافذة واستجابتها ثم أغلقتها. راجعت اسم المنتج والإصدار وUpgradeCode داخل `dist\StarkControl.msi` دون تثبيت أو ترقية. لم أوقّع الملفين رقميًا.
- النسخة الاحتياطية حُفظت محليًا خارج المستودع. شملت 1265 ملفًا بما فيها Git وتغييرات المحركات قبل إعادة التسمية. استبعدت مجلد التجارب الذي أنشأته ونقلته منفصلًا إلى `.tools\drivercheck` في المشروع الجديد. هذا المجلد كبير ويحتوي أدوات محمولة وتبعيات خاصة بالاختبار، ولا يدخل في Git أو المثبّت.
- تعثّر نقل الأصل إلى مجلد مؤقت عند .git، ورفضت المراجعة الآلية حذف الأصل والمجلد المؤقت. أعدت ملفات المصدر وتحققت من سلامة Git. بقي `strak-designs\designs-strak` بالنسخة القديمة وآثار النقل في `.stark-retired-20261228`. لا تستخدمهما للتطوير. لم أحذف المجلد الأب.
- بقي main والتاريخ وإعدادات Git. اجتاز المستودع فحص git fsck وتطابق HEAD مع a5a59c2 في [origin](https://github.com/yossef-ashraf/stark-desktop). لم أغيّر الريموت أو أرسل أي ملفات. التغييرات محلية بلا commit وتشمل ملفات جديدة غير متتبعة. راجعت .gitignore وأضفت استثناءات للأسرار والمفاتيح والقواعد وملفات البناء.
- عند وجود بيانات في %LOCALAPPDATA%\StarkDev يستخدمها البرنامج في مكانها حفاظًا على المسارات المطلقة. للتثبيت الجديد يستخدم %LOCALAPPDATA%\StarkControl. بقي التوافق مع أسماء شهادات الإصدار السابق وعلامات hosts. تجنّب تشغيل النسختين على البيانات نفسها. لم أغيّر PATH العام أو الثقة بالشهادات أو hosts.

## أهم الملفات والوظائف

| الملفات | ما يمكن استخدامه |
|---|---|
| StarkControl.csproj وStarkControl.wxs وProgram وActivation | الاسم والهوية وملف التشغيل واختصار Start ومثبّت المستخدم |
| Desktop وTheme وAppearance وNotice وOverview | لوحة CPU وRAM والأقراص وشريط الخدمات الحية (PostgreSQL/MySQL/Redis/Mailpit/Docker) والمستمعات والمشاريع، استعراض خدمات Windows وتصدير تقرير وملفات تعريف، تنسيق JSON، تأكيدات مخصصة متوافقة مع الوضع الداكن وRTL وسجل إشعارات. زر `Appearance` في الشريط الجانبي والداشبورد يبدّل بين العربية RTL والإنجليزية LTR والوضع الداكن والفاتح فوريًا دون إعادة تشغيل |
| Drivers.json وDrivers وDriverTools وInventory | عشرة مزودين و42 تعريفًا. من Create project اختر اللغة ونوع تطبيق Node والقالب وراجع الأمر واختر المجلد الأب. بعد الإنشاء يفتح نموذج الإعدادات للحفظ. تعرض Drivers أوامر الإصدار والتبعيات والبناء والاختبار حسب الأداة |
| Project وRunner وProjectSecrets وServices | اختيار نسخة لكل مشروع، منفذ تلقائي أو مفضل، تشفير متغيرات المشروع بحساب Windows الحالي عبر DPAPI وحجب قيمها في سجل الخادم. لا تنتقل هذه المتغيرات إلى الطرفية المستقلة |
| Proxy وTls | نطاقات إضافية مفصولة بفواصل مثل api.demo.test ونظائرها localhost، توجيه HTTP وHTTPS ودعم WebSocket. حدّث الشهادة بعد تغيير الأسماء. الأسماء المدارة مقيدة بنطاق test |
| EnvironmentCenter وProjectFiles | حدود ذاكرة PHP والرفع والتنفيذ لكل مشروع عبر خيارات التشغيل، منفذ افتراضي للمشاريع الجديدة، فتح php.ini وعرض الإضافات. تحرير Gemfile وملفات المصدر مع نسخ احتياطي وقيود الروابط والمحتوى الحساس |
| Containers وServices.json | 17 قالب خدمة (PostgreSQL وMySQL وMariaDB وRedis وValkey وMongoDB وMeilisearch وRabbitMQ وNATS وMemcached وMailpit وAdminer وNginx وCaddy وApache وGrafana وPrometheus) مع بانر حالة Docker Desktop الحي وزر Start Docker وDiscover وCompose وResources وHealth وLogs وOpen UI ↗ وCopy Address |

## نتائج الاختبار

| التقنية | ما نجح | ما بقي |
|---|---|---|
| PHP وLaravel وSymfony | HTTP للثلاثة. أنشأ Composer تطبيق Laravel وشغّل الترحيلات على عينة الاختبار. أضفت مسارًا لعينة Symfony بعد استجابة القالب الفارغ 404 | CodeIgniter اكتشاف فقط. إدارة إضافات PHP جزئية |
| Go وGin وFiber وEcho | نجح التشغيل وHTTP للأربعة. بُنيت القوالب. تحققت من Go 1.27.5 في Program Files وGOROOT وGOPATH ومسار النظام. استُخدم Go محمول قبل ظهور نسخة النظام | المشاريع الخارجية يجب أن تحترم المنفذ المحجوز |
| Laravel Go | تحققت من خيار --go وبنيت [القالب الرسمي](https://github.com/laravel/go/tree/a02091c) وفحصت help serve. نجح /up عبر go run . serve --host 127.0.0.1 --port مع المنفذ الفعلي | لم أختبر الواجهة وقاعدة القالب. مشغل المشاهدة المستقل يستخدم Air |
| Laravel Rust وRust وAxum وActix Web وRocket | تم تجهيز أداة GNU محمولة عبر MSYS2 UCRT64 داخل `.tools\drivercheck` بدون تثبيت MSVC أو تعديل PATH العام؛ اكتمل البناء ونجح التشغيل الحي `Laravel Rust OK` (`/up` 200 OK) | اختبار الواجهة الكاملة يتطلب قاعدة بيانات نشطة مطابقة لـ `.env` |
| Ruby Native وSinatra وRails | نجح HTTP عبر Ruby 4.1 محمول + MSYS2 DevKit + حزم `libvips`، وبناء `nio4r` وPuma، وتشغيل **Rails 8.1.4.1** مع ترحيلات SQLite واستجابة `Rails OK` و`railscheck.test / OK` | Hanami والعمال الخلفيون لم يُختبروا حيًا بعد |
| Python وDjango وFlask وFastAPI | نجح HTTP للأربعة باستخدام CPython 3.13.13 عبر uv وبيئة افتراضية. أمر python السابق يحيل إلى المتجر | Streamlit اكتشاف فقط |
| React وNext.js وNestJS وNuxt وExpress | نجح HTTP لعينات فعلية. أصلحت تمرير منفذ Vite عند وجود الحزم في المجلد الأب | Vue وAngular وSvelte وSvelteKit وAstro وFastify وAdonisJS اكتشاف فقط. لم أختبر كل مدير حزم أو تصيير بالمتصفح |
| .NET Native وASP.NET Core وBlazor | نجح HTTP للثلاثة بعد استخدام TcpListener في القالب الأصلي لضمان ملكية المنفذ | اختبارات خوادم التطوير فقط |
| Java Native وSpring Boot وDeno وBun | اكتشاف فقط | تتطلب تأكيد أدوات التشغيل واختبار أوامر البناء |
| الخدمات | نجح Mailpit إرسالًا واستقبالًا وNginx مع منع الوصول للملفات الخاصة وPostgreSQL بعنقود معزول واستعلام ونسخ واستعادة وإعادة تشغيل وإيقاف | توجد ملفات PostgreSQL 17 و18.4 وMySQL 8.4.2 وRedis 7.4.0. لم أختبر تشغيل MySQL وRedis. لم أوقف خدمات المستخدم |

نجحت اختبارات تعارض المنافذ وHTTPS للاسم الأساسي والفرعي ورفض SNI المجهول وعزل خادمين وإيقاف مجموعة وحفظ الإعدادات واسترجاعها وحماية DPAPI وقبول تعريف مخصص ورفض ملف تالف. اجتاز فحص WPF ثماني صفحات وخمس نوافذ. فحص النوافذ الجديدة اقتصر على الفتح والإغلاق.

## إضافة محرك أو خدمة

يفتح Drivers ملف drivers.json في مجلد بيانات المستخدم. أعد التشغيل بعد التحرير. أوامر التعريف تعمل بصلاحيات المستخدم بعد مراجعتها. لا تستورد ملفات من مصدر مجهول. لا توجد عزلة أمنية كاملة للإضافات. الاكتشاف يقرأ الملفات فقط. تنفذ أوامر الإنشاء ذات Files داخل مجلد جديد، والأوامر الأخرى في المجلد الأب. يستقبل الخادم HOST وPORT. المثال التالي يضيف نوع تطبيق Python دون إعادة بناء النظام.

```json
{
  "Providers": {},
  "Adapters": {
    "Local Python API": {
      "Provider": "Python",
      "File": "local_api.py",
      "Contains": "",
      "Run": "local_api.py --port {port}",
      "Create": "",
      "Actions": {"Test": "python -m unittest"},
      "Files": {},
      "Env": {"APP_HOST": "{host}", "APP_URL": "https://{domain}"},
      "Port": 8123,
      "Domain": "api.{name}.test"
    }
  }
}
```

لإضافة لغة، عرّف مفتاحًا في Providers بقيمة مثل `{"Exe":"sample.exe","Actions":{"Version":"sample --version","Build":"sample build","Test":"sample test"}}` ثم اربطه بمفتاح Provider. تقبل الخدمات ملف services.json في المجلد نفسه مثل `{"RedisLab":{"Image":"redis:7-alpine","Port":6379,"Data":"/data"}}`. اختر اسمًا ومنفذًا فريدين.

## حدود النسخة

- لم يكتمل توحيد التثبيت والتحديث والإزالة وإدارة PATH. تعمل عدة إجراءات في طرفية مستقلة. لا يوجد نظام شامل للإلغاء والتقدم وإعادة المحاولة وعزل الإضافات.
- لم يكتمل اختيار كل إصدارات القوالب وقواعد البيانات ومديري الحزم وTypeScript والتشغيل التلقائي. يتطلب حفظ المشروع وتشغيله إجراء المستخدم.
- التغطية جزئية للخدمات الخارجية وWSL وDocker وPodman وإدارة المستخدمين والصلاحيات والتخزين والوسطاء والمراقبة والبدء التلقائي. لم تُنفذ جميع المنتجات المطلوبة.
- لا تزال هناك فجوات في التعريب والألوان والإشعارات الدائمة والتحديثات وقياس الموارد لكل خدمة وفحص HTTP والطرفية المدمجة وPHP Profiler والإصلاح الآلي واستيراد ملفات الفريق.

## إعادة التحقق

```powershell
dotnet build src
dotnet run --project tests/drivers
Start-Process src/bin/Debug/net8.0-windows/StarkControl.exe -ArgumentList '--check-ui' -Wait
Start-Process src/bin/Debug/net8.0-windows/StarkControl.exe -ArgumentList '--check tests .tools/check.txt' -Wait
```

لاختبار PostgreSQL المعزول يلزم محرك متوافق في DBngin وتعيين STARK_CHECK_PG إلى 1 لعملية الاختبار. تقبل اختبارات التشغيل مسارات مشاريع موثوقة بعد `dotnet run --project tests/drivers --` وتنفّذ شيفرتها. النتائج المحلية في .tools/release-regression.txt و.tools/detection.txt وsrc/bin/Debug/net8.0-windows/check-ui.txt.
