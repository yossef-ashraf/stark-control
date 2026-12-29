# متابعة إصلاحات Stark Control

المرجع [تقرير المراجعة](Stark-Control-Audit-2026-12-29-AR.md). كل بند مفتوح للتحقق حتى توثيق اختبار القبول. قد يكون جزء من الإصلاح موجودًا في 0.10.2. لا تغلق أي بند بمجرد نجاح البناء.

- [x] [DB-01](Stark-Control-Audit-2026-12-29-AR.md#DB-01) P0 — هوية MySQL وRedis لا تكفي للسماح بالإيقاف الخارجي
- [x] [DB-02](Stark-Control-Audit-2026-12-29-AR.md#DB-02) P0 — عنوان التحقق قد يختلف عن عنوان الإيقاف
- [x] [NET-01](Stark-Control-Audit-2026-12-29-AR.md#NET-01) P0 — تخزين مفتاح جهة التصديق كملف قابل للنقل
- [x] [PMA-01](Stark-Control-Audit-2026-12-29-AR.md#PMA-01) P0 — المنفذ 8081 المشغول يفتح مباشرة دون إثبات هوية الخدمة
- [x] [DK-01](Stark-Control-Audit-2026-12-29-AR.md#DK-01) P0 — كلمة مرور موحدة مكتوبة داخل ملفات Compose المولدة
- [x] [QA-01](Stark-Control-Audit-2026-12-29-AR.md#QA-01) P0 — ملف EXE داخل MSI يختلف عن النسخة المنفردة تحت الإصدار نفسه
- [x] [DB-03](Stark-Control-Audit-2026-12-29-AR.md#DB-03) P1 — تسجيل الملكية لا يطابق PID الذي بدأه التطبيق
- [x] [DB-04](Stark-Control-Audit-2026-12-29-AR.md#DB-04) P1 — نجاح الإيقاف ممكن والمنفذ ما زال مشغولًا
- [x] [DB-05](Stark-Control-Audit-2026-12-29-AR.md#DB-05) P1 — مهلة PostgreSQL الفعلية أقصر من المطلوبة
- [x] [DB-06](Stark-Control-Audit-2026-12-29-AR.md#DB-06) P1 — عمليات النسخ والاستعادة الطويلة تشترك في مهلة الدقيقة
- [x] [DB-07](Stark-Control-Audit-2026-12-29-AR.md#DB-07) P1 — انتهاء انتظار MySQL أو Redis قد يترك خدمة خارج المتابعة
- [x] [DB-08](Stark-Control-Audit-2026-12-29-AR.md#DB-08) P1 — إعادة تشغيل قاعدة تستطيع إيقاف نسخة خارج الجلسة بلا حوار
- [x] [NET-02](Stark-Control-Audit-2026-12-29-AR.md#NET-02) P1 — تثبيت CA وإزالتها غير قابلين للتراجع بصورة موثوقة
- [x] [NET-03](Stark-Control-Audit-2026-12-29-AR.md#NET-03) P1 — مؤشر الثقة لا يختبر صلاحية الجذر والشهادة الفعلية
- [x] [NET-04](Stark-Control-Audit-2026-12-29-AR.md#NET-04) P1 — مزامنة hosts قد تكتب فوق تعديلات متزامنة
- [x] [NET-05](Stark-Control-Audit-2026-12-29-AR.md#NET-05) P1 — لا يمكن تنظيف آخر نطاق مسجّل من داخل المزامنة
- [x] [NET-06](Stark-Control-Audit-2026-12-29-AR.md#NET-06) P1 — قائمة أسماء HTTPS قديمة بعد تعديل الكتالوج
- [x] [PMA-02](Stark-Control-Audit-2026-12-29-AR.md#PMA-02) P1 — الزر الخاص بنسخة MySQL لا يضمن اختيارها
- [x] [PMA-03](Stark-Control-Audit-2026-12-29-AR.md#PMA-03) P1 — بدء حاوية موجودة بالاسم يتخطى فحص الملكية المستخدم في بقية الواجهة
- [x] [PMA-04](Stark-Control-Audit-2026-12-29-AR.md#PMA-04) P1 — اختيار مجلد phpMyAdmin بالاسم قد يشغّل مشروعًا مختلفًا
- [x] [RUN-01](Stark-Control-Audit-2026-12-29-AR.md#RUN-01) P1 — المنفذ المؤقت يستبدل تفضيل المستخدم عند الحفظ
- [x] [RUN-02](Stark-Control-Audit-2026-12-29-AR.md#RUN-02) P1 — قائمة CORS قد تحتوي أصلًا بلا مضيف
- [x] [RUN-03](Stark-Control-Audit-2026-12-29-AR.md#RUN-03) P1 — تشغيل مشروع مزدوج يتجاوز محتوى سكربت الجذر
- [x] [RUN-04](Stark-Control-Audit-2026-12-29-AR.md#RUN-04) P1 — إعدادات خاصة بتطبيق واحد تُفرض على أي زوج مطابق
- [x] [RUN-05](Stark-Control-Audit-2026-12-29-AR.md#RUN-05) P1 — القيم المحمية تصل إلى كل أطفال المشروع بالتساوي
- [x] [RUN-06](Stark-Control-Audit-2026-12-29-AR.md#RUN-06) P1 — تشخيص Ready يتجاهل بعض شروط التشغيل
- [x] [DK-02](Stark-Control-Audit-2026-12-29-AR.md#DK-02) P1 — بناء الصورة ينسخ مجلد المشروع بلا سياسة استثناء يولدها البرنامج
- [x] [DK-03](Stark-Control-Audit-2026-12-29-AR.md#DK-03) P1 — اسم الإطار لا يغيّر ناتج المولّد
- [x] [DK-04](Stark-Control-Audit-2026-12-29-AR.md#DK-04) P1 — قالب Java يبقي الحاوية حية من دون تشغيل التطبيق
- [x] [DK-05](Stark-Control-Audit-2026-12-29-AR.md#DK-05) P1 — قوالب Python وRuby تستخدم خادم ملفات بدل نقطة دخول المشروع
- [x] [DK-06](Stark-Control-Audit-2026-12-29-AR.md#DK-06) P1 — قالب PHP البسيط يفتقد جذر الويب الذي يفترضه Docker
- [x] [DK-07](Stark-Control-Audit-2026-12-29-AR.md#DK-07) P1 — قالب Bun لا ينشئ سكربت dev المطلوب
- [x] [DK-08](Stark-Control-Audit-2026-12-29-AR.md#DK-08) P1 — بعض العينات تربط العنوان الداخلي للحاوية بالحلقة المحلية
- [x] [DK-09](Stark-Control-Audit-2026-12-29-AR.md#DK-09) P1 — ربط مجلد المشروع قد يحجب الاعتمادات المثبتة داخل الصورة
- [x] [DK-10](Stark-Control-Audit-2026-12-29-AR.md#DK-10) P1 — التشغيل الجماعي لقوالب Docker يعيد استخدام نفس منافذ المضيف
- [x] [DK-11](Stark-Control-Audit-2026-12-29-AR.md#DK-11) P1 — مشروع Compose لا يدخل دورة إدارة المشاريع الأساسية
- [x] [CFG-01](Stark-Control-Audit-2026-12-29-AR.md#CFG-01) P1 — تلف projects.json يمنع الوصول إلى واجهة الاستعادة
- [x] [CFG-02](Stark-Control-Audit-2026-12-29-AR.md#CFG-02) P1 — فشل قراءة الإعدادات يختفي ثم قد يُستبدل الملف
- [x] [CFG-03](Stark-Control-Audit-2026-12-29-AR.md#CFG-03) P1 — تعيين Runtime يعدّل الكائن الفعلي قبل التحقق والحفظ
- [x] [CFG-04](Stark-Control-Audit-2026-12-29-AR.md#CFG-04) P1 — تعيين إطار لا يتحقق من ملف دخوله
- [x] [CFG-05](Stark-Control-Audit-2026-12-29-AR.md#CFG-05) P1 — ظهور كتالوج قديم عند وجود مجلدَي البيانات معًا
- [x] [DRV-01](Stark-Control-Audit-2026-12-29-AR.md#DRV-01) P1 — تعطل فحص الأدوات عند غياب مجلد مستخدم Windows
- [x] [DRV-02](Stark-Control-Audit-2026-12-29-AR.md#DRV-02) P1 — نسخة Node التي اختيرت في معالج الإنشاء قد تضيع
- [x] [DRV-03](Stark-Control-Audit-2026-12-29-AR.md#DRV-03) P1 — اختيار Python صراحة قد يزيح البيئة الافتراضية التي أنشأها المعالج
- [x] [UX-01](Stark-Control-Audit-2026-12-29-AR.md#UX-01) P1 — قراءة السجل تعيد بناء كل النص حتى دون بيانات جديدة
- [x] [QA-02](Stark-Control-Audit-2026-12-29-AR.md#QA-02) P1 — فشل فحص الواجهة قد يعطي رمز خروج ناجحًا
- [x] [QA-03](Stark-Control-Audit-2026-12-29-AR.md#QA-03) P1 — اختبار TLS يفترض وجود خطأ سلسلة حتى مع جذر موثوق
- [x] [DB-09](Stark-Control-Audit-2026-12-29-AR.md#DB-09) P2 — Start All وStop All قد ينتهيان بحالة جزئية غير موضحة
- [x] [DB-10](Stark-Control-Audit-2026-12-29-AR.md#DB-10) P2 — كلفة مرتفعة لمتابعة بدء المحرك وقراءة أخطائه
- [x] [DB-11](Stark-Control-Audit-2026-12-29-AR.md#DB-11) P2 — الفحص لا يضمن توافر أدوات الإدارة المساندة
- [x] [DB-12](Stark-Control-Audit-2026-12-29-AR.md#DB-12) P2 — الفرز والنسخ لا يدعمان كل أسماء قواعد PostgreSQL المعروضة
- [x] [NET-07](Stark-Control-Audit-2026-12-29-AR.md#NET-07) P2 — نطاق صحيح في شاشة الإعدادات يعطّل HTTPS للمجموعة
- [x] [NET-08](Stark-Control-Audit-2026-12-29-AR.md#NET-08) P2 — زر Open يعتمد HTTP دائمًا
- [x] [NET-09](Stark-Control-Audit-2026-12-29-AR.md#NET-09) P2 — تعديل Origin يحتاج اختبارات للواجهات الحقيقية
- [x] [NET-10](Stark-Control-Audit-2026-12-29-AR.md#NET-10) P2 — حالة البروكسي تفتقد سبب الانتقال إلى الروابط المباشرة
- [x] [PMA-05](Stark-Control-Audit-2026-12-29-AR.md#PMA-05) P2 — توقيت فتح المتصفح غير مرتبط بجاهزية واجهة الإدارة
- [x] [RUN-07](Stark-Control-Audit-2026-12-29-AR.md#RUN-07) P2 — سكربتات Vite المغلّفة تفقد وسائط المنفذ والمضيف
- [x] [RUN-08](Stark-Control-Audit-2026-12-29-AR.md#RUN-08) P2 — الاختيار التلقائي لا يشمل كل السكربتات المسموحة
- [x] [RUN-09](Stark-Control-Audit-2026-12-29-AR.md#RUN-09) P2 — المنفذ الذي يطلبه Nest قد يتجاوز التفضيل الصريح
- [x] [RUN-10](Stark-Control-Audit-2026-12-29-AR.md#RUN-10) P2 — حالة Running تعني وجود المستمع فقط
- [x] [RUN-11](Stark-Control-Audit-2026-12-29-AR.md#RUN-11) P2 — التوقف المؤقت لخدمة واحدة يؤثر على كل المسارات
- [x] [RUN-12](Stark-Control-Audit-2026-12-29-AR.md#RUN-12) P2 — فترة البدء ثابتة ثم يحدث إيقاف قسري
- [x] [RUN-13](Stark-Control-Audit-2026-12-29-AR.md#RUN-13) P2 — تأكيد تحرير المنفذ محدود بالمنفذ الرئيسي
- [x] [RUN-14](Stark-Control-Audit-2026-12-29-AR.md#RUN-14) P2 — إلغاء Restart يترك المشروع متوقفًا
- [x] [RUN-15](Stark-Control-Audit-2026-12-29-AR.md#RUN-15) P2 — تسجيل مسار مشروع فاشل أو قديم قد يترك رد 503
- [x] [DK-12](Stark-Control-Audit-2026-12-29-AR.md#DK-12) P2 — docker compose قد يستخدم ملفًا سابقًا دون توضيح الاختلاف
- [x] [DK-13](Stark-Control-Audit-2026-12-29-AR.md#DK-13) P2 — صورة Node وأوامر الأدوات تفترض npm وdev
- [x] [DK-14](Stark-Control-Audit-2026-12-29-AR.md#DK-14) P2 — تشغيل Docker لا يلغي الحاجة للأدوات المحلية عند الإنشاء
- [x] [DK-15](Stark-Control-Audit-2026-12-29-AR.md#DK-15) P2 — قالب Mailpit المنفرد لا ينشر منفذ SMTP
- [x] [DK-16](Stark-Control-Audit-2026-12-29-AR.md#DK-16) P2 — Open UI وCopy Address يعتمدان على الحقول الحالية
- [x] [DK-17](Stark-Control-Audit-2026-12-29-AR.md#DK-17) P2 — الصور والقوالب المتغيرة تصعّب إعادة إنتاج النتيجة
- [x] [DK-18](Stark-Control-Audit-2026-12-29-AR.md#DK-18) P2 — إلغاء عميل Docker لا يثبت إلغاء عملية المحرك
- [x] [CFG-06](Stark-Control-Audit-2026-12-29-AR.md#CFG-06) P2 — الاستعادة تطبق مجموعة تحقق أقل من إضافة مشروع
- [x] [CFG-07](Stark-Control-Audit-2026-12-29-AR.md#CFG-07) P2 — وصف Backups يوحي باستعادة أوسع من المتاح
- [x] [CFG-08](Stark-Control-Audit-2026-12-29-AR.md#CFG-08) P2 — إمكانية حفظ نص لا يستطيع المحرر فتحه مرة أخرى
- [x] [CFG-09](Stark-Control-Audit-2026-12-29-AR.md#CFG-09) P2 — ثلاثة أسماء ملفات شائعة مذكورة في النمط لكنها مرفوضة
- [x] [CFG-10](Stark-Control-Audit-2026-12-29-AR.md#CFG-10) P2 — حدود PHP غير الصحيحة تتحول إلى قيم فارغة عند الحفظ
- [x] [CFG-11](Stark-Control-Audit-2026-12-29-AR.md#CFG-11) P2 — تصدير التقرير ينسخ النص الظاهر حتى لو كان قسمًا آخر
- [x] [CFG-12](Stark-Control-Audit-2026-12-29-AR.md#CFG-12) P2 — سياسة إخفاء النص قد تمنع رؤية الأمر المطلوب تأكيده
- [x] [DRV-04](Stark-Control-Audit-2026-12-29-AR.md#DRV-04) P2 — أول علامة مطابقة تحسم النوع في المشاريع المختلطة
- [x] [DRV-05](Stark-Control-Audit-2026-12-29-AR.md#DRV-05) P2 — اختيار System PATH قد يستخدم مسارًا مُعيّنًا سابقًا
- [x] [DRV-06](Stark-Control-Audit-2026-12-29-AR.md#DRV-06) P2 — إعدادات خادم المواقع الثابتة لا تستخدم مفتاحًا واحدًا
- [x] [DRV-07](Stark-Control-Audit-2026-12-29-AR.md#DRV-07) P2 — ترتيب النسخ نصّي ويعرض أول قيمة كأنها الافتراضية
- [x] [DRV-08](Stark-Control-Audit-2026-12-29-AR.md#DRV-08) P2 — إغلاق معالج الإنشاء لا يلغي بقية مراحله
- [x] [DRV-09](Stark-Control-Audit-2026-12-29-AR.md#DRV-09) P2 — تعذر إعادة المحاولة بنفس الاسم بعد فشل إنشاء جزئي
- [x] [DRV-10](Stark-Control-Audit-2026-12-29-AR.md#DRV-10) P2 — مواقع Static تقبل نطاقًا ضيقًا من المسارات والأصول
- [x] [UX-02](Stark-Control-Audit-2026-12-29-AR.md#UX-02) P2 — فحص جدول TCP يتكرر لكل خدمة ولكل طلب
- [x] [UX-03](Stark-Control-Audit-2026-12-29-AR.md#UX-03) P2 — حل عناوين N مشروعًا يعيد تكوين القائمة N مرة
- [x] [UX-04](Stark-Control-Audit-2026-12-29-AR.md#UX-04) P2 — اكتشاف الأدوات والملفات يتم أحيانًا على خيط الواجهة
- [x] [UX-05](Stark-Control-Audit-2026-12-29-AR.md#UX-05) P2 — تحديث Quick Services قد يفشل بصمت أو يعرض حالة سابقة
- [x] [UX-06](Stark-Control-Audit-2026-12-29-AR.md#UX-06) P2 — زر عام مشغول يمنع أوامر أخرى بلا رسالة
- [x] [UX-07](Stark-Control-Audit-2026-12-29-AR.md#UX-07) P2 — البحث في LaunchPicker ضعيف القراءة في الوضع الداكن
- [x] [UX-08](Stark-Control-Audit-2026-12-29-AR.md#UX-08) P2 — نص الحالة صغير وبعض ألوانه ضعيفة على الأبيض
- [x] [UX-09](Stark-Control-Audit-2026-12-29-AR.md#UX-09) P2 — الترجمة تعتمد على النص الحالي وتفوت بعض القيم الديناميكية
- [x] [UX-10](Stark-Control-Audit-2026-12-29-AR.md#UX-10) P2 — اتجاه النص الفني والحد الأدنى للحجم قد يعيقان الاستخدام
- [x] [UX-11](Stark-Control-Audit-2026-12-29-AR.md#UX-11) P2 — إيقاف Mailpit من الشريط المختصر يتجاوز تنبيه فقد الرسائل
- [x] [UX-12](Stark-Control-Audit-2026-12-29-AR.md#UX-12) P2 — عدد الرسائل المعروض يتوقف عند 50
- [x] [QA-04](Stark-Control-Audit-2026-12-29-AR.md#QA-04) P2 — اجتياز 42 تعريفًا لا يختبر أوامر الإنشاء والتشغيل
- [x] [QA-05](Stark-Control-Audit-2026-12-29-AR.md#QA-05) P2 — فحص صفحات WPF لا يختبر كل ما يوحي به الاسم
- [x] [QA-06](Stark-Control-Audit-2026-12-29-AR.md#QA-06) P2 — نتيجة PostgreSQL في فحص التكامل لها مستويان مختلفان
- [ ] [QA-07](Stark-Control-Audit-2026-12-29-AR.md#QA-07) P2 — التوقيع الرقمي وتجربة دورة MSI غير مكتملين
- [x] [QA-08](Stark-Control-Audit-2026-12-29-AR.md#QA-08) P2 — أدلة التحقق المنشورة تتبع إصدارات مختلفة
- [x] [QA-09](Stark-Control-Audit-2026-12-29-AR.md#QA-09) P2 — بناء الأيقونة يعتمد على مجلد محلي غير متتبع
- [x] [QA-10](Stark-Control-Audit-2026-12-29-AR.md#QA-10) P2 — تعريف السلوك موزع بين ملفات متعددة وطبقة العرض
- [x] [UX-13](Stark-Control-Audit-2026-12-29-AR.md#UX-13) P3 — تكرار عناصر النسخ في بطاقة PostgreSQL
- [x] [UX-14](Stark-Control-Audit-2026-12-29-AR.md#UX-14) P3 — مؤشر تركيز لوحة المفاتيح في قائمة المشاريع غير واضح

QA-01 · 0.10.2 · WiX extracted payload = EXE · SHA256 F9BB1C34A8FF6B94B7CFBF41A3BAA69274F0A015D6698E75FBB7B37C2A833A00 · Recheck after every rebuild.
DB-01 · EnvironmentChecks.CheckDatabaseIdentity · PASS · MySQL/Redis shared binary, different data folders, changed PID and start time rejected.
DB-02 · PASS · IPv4/IPv6 ordering, duplicate and wildcard ambiguity. Mock listeners only. No database shutdown performed.
NET-01 · Windows trust store lifecycle excluded from host tests. See isolated ACL verification below.

PMA-01 · --check PASS. LocalAdminOwned and AdminContainer reject mismatched PID, conflicting listeners, port, target and wildcard mapping. Ownership rechecked before opening.

DK-01 · PASS independent project keys, repeatable lookup, DPAPI, Docker Compose config --quiet with all services. Existing projects not rewritten.

NET-01 · PASS isolated SaveAuthority, protected user ACL, simulated trust callback, cancellation, migration and DPAPI verification. No changes to Windows root store.

DB-03 DB-04 DB-05 DB-08 DB-09 · CheckDatabaseActions PASS. PID and timestamp mismatch, retained and reused port, timeout > 90s, cancelled restart and failure midway through three simulated instances.

DB-12 · PASS isolated PostgreSQL cluster. createdb and pg_dump for Arabic and spaced identifiers, plus dump/restore/restart for postgres.

DB-06 DB-07 DB-10 DB-11 · PASS stage timeout mock, pending-process guard and stale PID, 1 MB log tail, missing client. PostgreSQL positive path separately checked in isolated cluster.

NET-04 NET-05 · CheckHosts PASS on temporary files. Concurrent edit rejected, last domain removed, manual conflict refused and UTF-8/BOM/UTF-16 retained. UAC path not run.

NET-03 NET-06 NET-07 NET-08 NET-10 · PASS live TLS coverage add/remove, leaf expiry cap, domain 248/249/253, HTTP fallback and direct routing, DNS fallback note. Trusted branch conditional on session CA.

NET-09 · Live HTTP/HTTPS 302, cookie, matched and foreign Origin, WS/WSS upgrade and payload passed on Node fixture.

PMA-02 PMA-03 PMA-04 · --check validated target and managed label. Explicit folder picker, local configuration confirmation, Job attachment, Docker immutable ID and host mapping checks. Local PHP config remains under user control.

RUN-01 RUN-02 RUN-03 RUN-04 RUN-05 · PASS occupied preference JSON roundtrip, pair/root override, CORS HTTPS alias, explicit variable preservation, API-only scope. Existing unscoped variables retain compatibility.

RUN-06 RUN-07 RUN-08 RUN-09 RUN-13 RUN-14 · CheckScripts + live pair port rebind PASS. Restart confirmation now precedes Stop with owned Next lock recheck afterwards. UI cancellation verified by code path.

CFG-01 CFG-02 CFG-05 CFG-06 CFG-08 CFG-09 · CheckRecovery PASS damaged catalog retained and restored, duplicate rejected, settings write guard and rollback, home precedence and dotfile/content checks.

CFG-03 CFG-04 CFG-10 DRV-01 DRV-07 · CheckRecovery PASS blocked incompatible runtime, forced write failure rollback, PHP memory boundaries, blank inventory root and version comparison 3.12 vs 3.9.

DRV-02 DRV-03 DRV-05 UX-01 UX-02 · PASS selected Node, System PATH and venv samples. 20 unchanged log reads reused one instance, next write invalidated. Poll uses a shared TCP snapshot, HTTP requests still perform fresh checks.

QA-02 QA-05 QA-06 UX-09 CFG-12 · Forced WPF failure exit 1 then normal exit 0 PASS, actual DataGrid filter, picker fixture, Arabic and English state, explicit optional test skip labels, confirmation redaction fixture.

DK-02 DK-04 DK-05 DK-06 DK-07 DK-09 · Real Docker Compose image builds and host HTTP content PASS Java Native, Python Native, Ruby Native, PHP, Bun and Express sample. .env.local absent from each. No host source bind masking dependencies. Framework variants require independent checks.

DK-10 DK-11 DK-12 DK-13 DK-14 DK-15 DK-16 DK-17 · Docker Redis + Mailpit SMTP and inbox passed. Checked conflicting ports, Compose ps after JSON reload, four filenames, pnpm start and digest syntax. Native creation is explicit. Compose lifecycle remains separate from native Start All. Tags can still change unless pinned by digest.

RUN-10 RUN-11 RUN-12 RUN-15 NET-02 QA-03 PMA-05 · Debug PASS TCP ownership, group stop, stale route 404, issuer migration, cancellation and TLS policy fixtures. Startup timeout configurable. Window close attempted where supported. Child exit stops required group. CA store and phpMyAdmin browser paths reviewed without changing real trust or opening a database.

CFG-07 CFG-11 UX-03 UX-04 UX-05 UX-06 UX-07 UX-08 UX-11 UX-12 UX-13 UX-14 DRV-08 DRV-09 QA-09 · WPF --check-ui exit 0 including driver dialog. Reviewed batch refresh, background scans, health export restrictions, catalog restore labels, busy notice, colors, focus, mail confirmation/count, footer reset and creation guard/import recovery. No manual accessibility certification. Clean npm ci icon SHA256 matched 40FFE1CB3EEB7D6828C4BCDCC3F26E714B99E6D64F8F91F8141F6204A7C937D8.

DRV-04 DRV-06 DRV-10 UX-10 · Mixed Deno/Bun and Composer description-only fixture PASS. Static default persisted and cleared in temporary settings. Nginx served sample+app.webmanifest as application/manifest+json. WPF sidebar toggle, Arabic/English and theme checks PASS. Manual DPI testing outstanding.

DK-03 DK-08 DK-18 QA-04 QA-10 · 42 detection and generated file contracts PASS. Independent native scaffolds PHP, Go and .NET Native passed body checks and stop. Six Docker samples passed HTTP and ps cleanup checks. ComposeTemplates separated from WPF. Cancellation checked before launch, state reconciliation on interrupted commands reviewed. No guarantee that the Docker daemon cancels work.

QA-08 · [0.10.2 verification](VERIFICATION-0.10.2.md) records final EXE and MSI hashes, suite coverage and exclusions. git diff --check PASS. QA-07 remains open until signed builds and isolated MSI lifecycle pass.

QA-07 · Partial · Compiled MSI sequence verified with Test-PackageOrder.ps1. Removal moved from 1401 to 1501 inside the transaction. Failure injection confined to test package. Rebuilt payload hash matched. Sandbox and signing success still pending.
