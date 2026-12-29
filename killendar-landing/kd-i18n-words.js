// The site says what Killendar does, in every language. The English text is in the pages.
// Load after the other kd-i18n files, whose older texts it replaces, and before kd.js.
(function () {
  // Each language: the tagline, "Works offline", the last two lines of the note under the downloads, the hidden line,
  // the sentence that goes from "The app" on the About page, and there also the words before and after.
  var texts = {
    "es": [
      "Un calendario con cifrado opcional y sincronización cifrada entre tus dispositivos.",
      "Mes, semana, día, agenda y año, con categorías y repeticiones, funcionan en el propio teléfono, con o sin conexión.",
      "La sincronización enlaza tus dispositivos con un código.", "Todo se cifra antes de salir de ellos.",
      "Tu calendario. Tu archivo. Tu contraseña.",
      "No hay ningún servicio que registrar, ni cuenta, ni suscripción. ", ", sin telemetría ni subidas automáticas", ""
    ],
    "fr": [
      "Un calendrier avec chiffrement facultatif et synchronisation chiffrée entre vos appareils.",
      "Mois, semaine, jour, agenda et année, avec les catégories et les répétitions, fonctionnent sur le téléphone lui-même, avec ou sans connexion.",
      "La synchronisation relie vos appareils avec un code.", "Tout est chiffré avant de les quitter.",
      "Votre calendrier. Votre fichier. Votre mot de passe.",
      "Aucun service à enregistrer, aucun compte, aucun abonnement. ", ", sans télémétrie ni envoi automatique", ""
    ],
    "de": [
      "Ein Kalender mit optionaler Verschlüsselung und verschlüsselter Synchronisierung zwischen deinen Geräten.",
      "Monat, Woche, Tag, Agenda und Jahr, mit Kategorien und Wiederholungen, laufen alle auf dem Handy selbst, mit und ohne Verbindung.",
      "Die Synchronisierung koppelt deine Geräte mit einem Code.", "Alles wird verschlüsselt, bevor es sie verlässt.",
      "Dein Kalender. Deine Datei. Dein Passwort.",
      "Es gibt keinen Dienst zu registrieren, kein Konto und kein Abonnement. ", ", ohne Telemetrie oder automatische Uploads", ""
    ],
    "it": [
      "Un calendario con cifratura facoltativa e sincronizzazione cifrata tra i tuoi dispositivi.",
      "Mese, settimana, giorno, agenda e anno, con categorie e ripetizioni, funzionano sul telefono stesso, con o senza connessione.",
      "La sincronizzazione abbina i tuoi dispositivi con un codice.", "Tutto viene cifrato prima di lasciarli.",
      "Il tuo calendario. Il tuo file. La tua password.",
      "Nessun servizio da registrare, nessun account, nessun abbonamento. ", ", senza telemetria o caricamenti automatici", ""
    ],
    "pt": [
      "Um calendário com criptografia opcional e sincronização criptografada entre seus dispositivos.",
      "Mês, semana, dia, agenda e ano, com categorias e repetições, funcionam no próprio celular, com ou sem conexão.",
      "A sincronização conecta seus dispositivos com um código.", "Tudo é criptografado antes de sair deles.",
      "Seu calendário. Seu arquivo. Sua senha.",
      "Não há serviço para registrar, nem conta, nem assinatura. ", ", sem telemetria nem envios automáticos", ""
    ],
    "nb": [
      "En kalender med valgfri kryptering og kryptert synkronisering mellom enhetene dine.",
      "Måned, uke, dag, agenda og år, med kategorier og gjentakelser, kjører på selve telefonen, med eller uten tilkobling.",
      "Synkroniseringen kobler enhetene dine sammen med en kode.", "Alt krypteres før det forlater dem.",
      "Din kalender. Din fil. Ditt passord.",
      "Det er ingen tjeneste å registrere, ingen konto og intet abonnement. ", ", uten telemetri eller automatisk opplasting", ""
    ],
    "sv": [
      "En kalender med valfri kryptering och krypterad synkronisering mellan dina enheter.",
      "Månad, vecka, dag, agenda och år, med kategorier och upprepningar, körs i själva mobilen, med eller utan anslutning.",
      "Synkroniseringen parkopplar dina enheter med en kod.", "Allt krypteras innan det lämnar dem.",
      "Din kalender. Din fil. Ditt lösenord.",
      "Det finns ingen tjänst att registrera, inget konto och ingen prenumeration. ", ", utan telemetri eller automatiska uppladdningar", ""
    ],
    "pl": [
      "Kalendarz z opcjonalnym szyfrowaniem i szyfrowaną synchronizacją między Twoimi urządzeniami.",
      "Miesiąc, tydzień, dzień, agenda i rok, z kategoriami i powtarzaniem, działają w samym telefonie, z połączeniem i bez niego.",
      "Synchronizacja łączy Twoje urządzenia za pomocą kodu.", "Wszystko jest szyfrowane, zanim je opuści.",
      "Twój kalendarz. Twój plik. Twoje hasło.",
      "Nie ma usługi do zarejestrowania, konta ani subskrypcji. ", ", bez telemetrii i automatycznego wysyłania", ""
    ],
    "cs": [
      "Kalendář s volitelným šifrováním a šifrovanou synchronizací mezi vašimi zařízeními.",
      "Měsíc, týden, den, agenda a rok, s kategoriemi a opakováním, to vše běží přímo v telefonu, s připojením i bez něj.",
      "Synchronizace spáruje vaše zařízení pomocí kódu.", "Vše se zašifruje, než je opustí.",
      "Váš kalendář. Váš soubor. Vaše heslo.",
      "Žádná služba k registraci, žádný účet, žádné předplatné. ", ", bez telemetrie a automatického odesílání", ""
    ],
    "hu": [
      "Naptár választható titkosítással és titkosított szinkronizálással az eszközei között.",
      "A hónap, hét, nap, napirend és év nézet, a kategóriákkal és ismétlődésekkel együtt, mind magán a telefonon fut, kapcsolattal és anélkül is.",
      "A szinkronizálás egy kóddal párosítja az eszközeit.", "Minden titkosítva van, mielőtt elhagyja őket.",
      "Az Ön naptára. Az Ön fájlja. Az Ön jelszava.",
      "Nincs regisztrálandó szolgáltatás, nincs fiók, nincs előfizetés. ", ", telemetria és automatikus feltöltés nélkül", ""
    ],
    "sl": [
      "Koledar z izbirnim šifriranjem in šifrirano sinhronizacijo med tvojimi napravami.",
      "Mesec, teden, dan, dnevni red in leto, s kategorijami in ponovitvami, delujejo na samem telefonu, s povezavo ali brez nje.",
      "Sinhronizacija poveže tvoje naprave s kodo.", "Vse se šifrira, preden jih zapusti.",
      "Tvoj koledar. Tvoja datoteka. Tvoje geslo.",
      "Ni storitve za registracijo, ni računa in ni naročnine. ", ", brez telemetrije in samodejnega nalaganja", ""
    ],
    "tr": [
      "İsteğe bağlı şifrelemeli ve cihazlarınız arasında şifreli senkronizasyonlu bir takvim.",
      "Ay, hafta, gün, ajanda ve yıl görünümleri, kategoriler ve yinelemelerle birlikte telefonun kendisinde çalışır; bağlantı olsa da olmasa da.",
      "Senkronizasyon cihazlarınızı bir kodla eşleştirir.", "Her şey cihazlarınızdan çıkmadan önce şifrelenir.",
      "Sizin takviminiz. Sizin dosyanız. Sizin parolanız.",
      "Kaydedilecek bir hizmet, hesap ve abonelik yoktur. ", "telemetri ve otomatik yükleme olmadan ", ""
    ],
    "ru": [
      "Календарь с необязательным шифрованием и зашифрованной синхронизацией между вашими устройствами.",
      "Месяц, неделя, день, расписание и год, с категориями и повторами, работают в самом телефоне, с подключением и без него.",
      "Синхронизация связывает ваши устройства с помощью кода.", "Всё шифруется до отправки с них.",
      "Ваш календарь. Ваш файл. Ваш пароль.",
      "Не нужно регистрировать службу, нет учётной записи и подписки. ", ", без телеметрии и автоматической отправки", ""
    ],
    "uk": [
      "Календар із необов'язковим шифруванням і зашифрованою синхронізацією між вашими пристроями.",
      "Місяць, тиждень, день, розклад і рік, з категоріями та повторами, працюють у самому телефоні, зі з'єднанням і без нього.",
      "Синхронізація поєднує ваші пристрої за допомогою коду.", "Усе шифрується до надсилання з них.",
      "Ваш календар. Ваш файл. Ваш пароль.",
      "Не потрібно реєструвати службу, немає облікового запису й підписки. ", ", без телеметрії й автоматичного надсилання", ""
    ],
    "kk": [
      "Қосымша шифрлауы және құрылғыларыңыз арасында шифрланған синхрондауы бар күнтізбе.",
      "Ай, апта, күн, күн тәртібі және жыл көріністері санаттар мен қайталаулармен бірге телефонның өзінде жұмыс істейді, байланыс болса да, болмаса да.",
      "Синхрондау құрылғыларыңызды код арқылы жұптайды.", "Бәрі құрылғыдан шықпай тұрып шифрланады.",
      "Сіздің күнтізбеңіз. Сіздің файлыңыз. Сіздің құпиясөзіңіз.",
      "Тіркелетін қызмет, тіркелгі және жазылым жоқ. ", "телеметриясыз және автоматты жүктеп жіберусіз ", ""
    ],
    "vi": [
      "Lịch có mã hóa tùy chọn và đồng bộ được mã hóa giữa các thiết bị của bạn.",
      "Tháng, tuần, ngày, lịch biểu và năm, cùng danh mục và lặp lại, đều chạy ngay trên điện thoại, dù có kết nối hay không.",
      "Đồng bộ ghép nối các thiết bị của bạn bằng một mã.", "Mọi thứ được mã hóa trước khi rời khỏi thiết bị.",
      "Lịch của bạn. Tệp của bạn. Mật khẩu của bạn.",
      "Không có dịch vụ nào cần đăng ký, không tài khoản, không đăng ký trả phí. ", ", không có đo từ xa hay tự động tải lên", ""
    ],
    "id": [
      "Kalender dengan enkripsi opsional dan sinkronisasi terenkripsi antarperangkat Anda.",
      "Tampilan bulan, minggu, hari, agenda, dan tahun, lengkap dengan kategori dan pengulangan, semuanya berjalan di ponsel itu sendiri, dengan atau tanpa koneksi.",
      "Sinkronisasi memasangkan perangkat Anda dengan sebuah kode.", "Semuanya dienkripsi sebelum meninggalkan perangkat.",
      "Kalender Anda. Berkas Anda. Kata sandi Anda.",
      "Tidak ada layanan yang perlu didaftarkan, tanpa akun, dan tanpa langganan. ", ", tanpa telemetri atau unggahan otomatis", ""
    ],
    "ja": [
      "暗号化を選べて、デバイス間の同期も暗号化されるカレンダー。",
      "月、週、日、予定一覧、年の各表示は、カテゴリや繰り返しも含めてすべてスマートフォン本体で動作します。接続があってもなくても使えます。",
      "同期はコードでデバイスをペアリングします。", "すべてデバイスを出る前に暗号化されます。",
      "あなたのカレンダー。あなたのファイル。あなたのパスワード。",
      "登録するサービスも、アカウントも、サブスクリプションもありません。", "ローカルで処理し、テレメトリや自動アップロードは行いません。", "ローカルで処理します。"
    ],
    "ko": [
      "선택적으로 암호화할 수 있고 기기 간 동기화도 암호화되는 캘린더.",
      "월, 주, 일, 일정 목록, 연 보기는 범주와 반복까지 모두 휴대폰 자체에서 실행됩니다. 연결이 있어도 없어도 됩니다.",
      "동기화는 코드로 기기를 페어링합니다.", "모든 내용은 기기를 떠나기 전에 암호화됩니다.",
      "내 캘린더. 내 파일. 내 암호.",
      "등록할 서비스도, 계정도, 구독도 없습니다. ", "처리되며 원격 분석이나 자동 업로드는 없습니다.", "처리됩니다."
    ],
    "zh-CN": [
      "可选择加密的日历，设备之间的同步也经过加密。",
      "月、周、日、日程和年视图，连同类别和重复，都在手机本机上运行，有没有网络都能用。",
      "同步用代码配对您的设备。", "所有内容在离开设备之前都会加密。",
      "您的日历。您的文件。您的密码。",
      "无需注册服务，没有账户，也没有订阅。", "处理，不发送遥测数据，也不会自动上传。", "处理。"
    ],
    "zh-TW": [
      "可選擇加密的行事曆，裝置之間的同步也經過加密。",
      "月、週、日、行程和年檢視，連同類別和重複，都在手機本機上執行，有沒有網路都能用。",
      "同步用代碼配對您的裝置。", "所有內容在離開裝置之前都會加密。",
      "您的行事曆。您的檔案。您的密碼。",
      "無須註冊服務，沒有帳號，也沒有訂閱。", "處理，不傳送遙測資料，也不會自動上傳。", "處理。"
    ],
    "bn": [
      "ঐচ্ছিক এনক্রিপশন এবং আপনার ডিভাইসগুলোর মধ্যে এনক্রিপ্ট করা সিঙ্কসহ একটি ক্যালেন্ডার।",
      "মাস, সপ্তাহ, দিন, সূচি ও বছর ভিউ, বিভাগ ও পুনরাবৃত্তিসহ, সবই ফোনেই চলে, সংযোগ থাকুক বা না থাকুক।",
      "সিঙ্ক একটি কোড দিয়ে আপনার ডিভাইসগুলো যুক্ত করে।", "ডিভাইস ছাড়ার আগেই সবকিছু এনক্রিপ্ট হয়।",
      "আপনার ক্যালেন্ডার। আপনার ফাইল। আপনার পাসওয়ার্ড।",
      "নিবন্ধন করার মতো কোনো সার্ভিস নেই, অ্যাকাউন্ট নেই, সাবস্ক্রিপশন নেই। ", "প্রক্রিয়াকৃত হয়, টেলিমেট্রি বা স্বয়ংক্রিয় আপলোড নেই।", "প্রক্রিয়াকৃত হয়।"
    ],
    "hi": [
      "वैकल्पिक एन्क्रिप्शन और आपके डिवाइसों के बीच एन्क्रिप्टेड सिंक वाला कैलेंडर।",
      "माह, सप्ताह, दिन, एजेंडा और वर्ष दृश्य, श्रेणियों और दोहराव के साथ, सब फ़ोन पर ही चलते हैं, कनेक्शन हो या न हो।",
      "सिंक एक कोड से आपके डिवाइसों को जोड़ता है।", "सब कुछ डिवाइस से निकलने से पहले एन्क्रिप्ट होता है।",
      "आपका कैलेंडर। आपकी फ़ाइल। आपका पासवर्ड।",
      "रजिस्टर करने के लिए कोई सेवा नहीं, कोई खाता नहीं, कोई सदस्यता नहीं। ", "प्रोसेस होता है, कोई टेलीमेट्री या स्वचालित अपलोड नहीं है।", "प्रोसेस होता है।"
    ],
    "ar": [
      "تقويم بتشفير اختياري ومزامنة مشفّرة بين أجهزتك.",
      "يعمل عرض الشهر والأسبوع واليوم وجدول الأعمال والسنة، مع الفئات والتكرار، على الهاتف نفسه، مع اتصال أو من دونه.",
      "تقرن المزامنة أجهزتك برمز.", "يُشفَّر كل شيء قبل أن يغادرها.",
      "تقويمك. ملفك. كلمة مرورك.",
      "لا توجد خدمة لتسجيلها، ولا حساب، ولا اشتراك. ", "، بلا بيانات تتبع ولا عمليات رفع تلقائية", ""
    ],
    "he": [
      "לוח שנה עם הצפנה אופציונלית וסנכרון מוצפן בין המכשירים שלכם.",
      "חודש, שבוע, יום, יומן פגישות ושנה, עם קטגוריות והחזרות, פועלים בטלפון עצמו, עם חיבור או בלעדיו.",
      "הסנכרון מצמיד את המכשירים שלכם בעזרת קוד.", "הכול מוצפן לפני שהוא יוצא מהם.",
      "לוח השנה שלכם. הקובץ שלכם. הסיסמה שלכם.",
      "אין שירות לרשום, אין חשבון ואין מנוי. ", ", ללא טלמטריה וללא העלאות אוטומטיות", ""
    ],
    "fa": [
      "تقویمی با رمزگذاری اختیاری و همگام‌سازی رمزگذاری‌شده بین دستگاه‌های شما.",
      "نمای ماه، هفته، روز، دستور کار و سال، با دسته‌ها و تکرارها، همگی روی خود گوشی اجرا می‌شوند، با اتصال یا بدون آن.",
      "همگام‌سازی دستگاه‌های شما را با یک کد جفت می‌کند.", "همه چیز پیش از خروج از دستگاه رمزگذاری می‌شود.",
      "تقویم شما. فایل شما. گذرواژه‌ی شما.",
      "سرویسی برای ثبت‌نام نیست، حساب و اشتراکی هم در کار نیست. ", "، بدون تله‌متری و بدون بارگذاری خودکار", ""
    ],
    "ur": [
      "ایک کیلنڈر جس میں انکرپشن اختیاری ہے اور آپ کی ڈیوائسز کے درمیان مطابقت پذیری انکرپٹڈ۔",
      "ماہانہ، ہفتہ وار، روزانہ، ایجنڈا اور سالانہ منظر، زمروں اور تکرار کے ساتھ، سب فون ہی پر چلتے ہیں، کنکشن ہو یا نہ ہو۔",
      "مطابقت پذیری ایک کوڈ سے آپ کی ڈیوائسز کو جوڑتی ہے۔", "ہر چیز ڈیوائس سے نکلنے سے پہلے انکرپٹ ہو جاتی ہے۔",
      "آپ کا کیلنڈر۔ آپ کی فائل۔ آپ کا پاس ورڈ۔",
      "رجسٹر کرنے کے لیے کوئی سروس نہیں، کوئی اکاؤنٹ نہیں، کوئی سبسکرپشن نہیں۔ ", "پراسیس ہوتا ہے، نہ ٹیلی میٹری ہے اور نہ خودکار اپ لوڈ۔", "پراسیس ہوتا ہے۔"
    ]
  };
  Object.keys(texts).forEach(function (locale) {
    var words = I18N[locale], own = texts[locale];
    if (!words) return;
    words.tag = own[0];
    words.and_work_d = own[1];
    if (words.note) words.note = words.note.split(/<br\s*\/?>/)[0] + "<br>" + own[2] + "<br>" + own[3];
    words.egg = own[4];
    if (words.app_p1) words.app_p1 = words.app_p1.replace(own[5], "");
    if (words.app_p2) words.app_p2 = words.app_p2.replace(own[6], own[7]);
  });

  // The first picture on the front page: the window with three phones in front of it.
  var together = {
    "es": "El mismo calendario en el ordenador y en tres teléfonos: mes, agenda y sincronización",
    "fr": "Le même calendrier sur l'ordinateur et sur trois téléphones : mois, agenda et synchronisation",
    "de": "Derselbe Kalender auf dem Computer und auf drei Handys: Monat, Agenda und Synchronisierung",
    "it": "Lo stesso calendario sul computer e su tre telefoni: mese, agenda e sincronizzazione",
    "pt": "O mesmo calendário no computador e em três celulares: mês, agenda e sincronização",
    "nb": "Den samme kalenderen på datamaskinen og på tre telefoner: måned, agenda og synkronisering",
    "sv": "Samma kalender på datorn och på tre mobiler: månad, agenda och synkronisering",
    "pl": "Ten sam kalendarz na komputerze i na trzech telefonach: miesiąc, agenda i synchronizacja",
    "cs": "Tentýž kalendář v počítači a na třech telefonech: měsíc, agenda a synchronizace",
    "hu": "Ugyanaz a naptár a számítógépen és három telefonon: hónap, napirend és szinkronizálás",
    "sl": "Isti koledar v računalniku in na treh telefonih: mesec, dnevni red in sinhronizacija",
    "tr": "Aynı takvim bilgisayarda ve üç telefonda: ay, ajanda ve senkronizasyon",
    "ru": "Один и тот же календарь на компьютере и на трёх телефонах: месяц, повестка и синхронизация",
    "uk": "Той самий календар на комп'ютері й на трьох телефонах: місяць, порядок денний і синхронізація",
    "kk": "Компьютердегі және үш телефондағы бір күнтізбе: ай, күн тәртібі және синхрондау",
    "vi": "Cùng một lịch trên máy tính và trên ba điện thoại: tháng, lịch trình và đồng bộ",
    "id": "Kalender yang sama di komputer dan di tiga ponsel: bulan, agenda, dan sinkronisasi",
    "ja": "パソコンと3台のスマートフォンに表示された同じカレンダー：月、予定一覧、同期",
    "ko": "컴퓨터와 휴대폰 세 대에 표시된 같은 캘린더: 월, 일정 목록, 동기화",
    "zh-CN": "电脑和三部手机上的同一个日历：月、日程和同步",
    "zh-TW": "電腦和三支手機上的同一個行事曆：月、行程和同步",
    "bn": "কম্পিউটারে ও তিনটি ফোনে একই ক্যালেন্ডার: মাস, এজেন্ডা ও সিঙ্ক",
    "hi": "कंप्यूटर और तीन फ़ोन पर वही कैलेंडर: माह, एजेंडा और सिंक",
    "ar": "التقويم نفسه على الكمبيوتر وعلى ثلاثة هواتف: الشهر وجدول الأعمال والمزامنة",
    "he": "אותו לוח שנה במחשב ובשלושה טלפונים: חודש, יומן פגישות וסנכרון",
    "fa": "همان تقویم روی رایانه و سه گوشی: ماه، دستور کار و همگام‌سازی",
    "ur": "وہی کیلنڈر کمپیوٹر پر اور تین فونوں پر: مہینہ، ایجنڈا اور مطابقت پذیری"
  };
  Object.keys(together).forEach(function (locale) { if (I18N[locale]) I18N[locale].kd_shot_20 = together[locale]; });

  // Sync in the front page's Android tab, in two sentences.
  var sync = {
    "es": "Activa la sincronización, escanea un código con el teléfono o escríbelo en otro ordenador, y todos muestran el mismo calendario. Todo se cifra en tu dispositivo antes de enviarse, y solo tus dispositivos y tu código de recuperación pueden abrirlo.",
    "fr": "Activez la synchronisation, scannez un code avec votre téléphone ou saisissez-le sur un autre ordinateur, et tous affichent le même calendrier. Tout est chiffré sur votre appareil avant l'envoi, et seuls vos appareils et votre code de récupération peuvent l'ouvrir.",
    "de": "Schalten Sie die Synchronisierung ein, scannen Sie einen Code mit dem Handy oder tippen Sie ihn auf einem anderen Computer ein, und alle zeigen denselben Kalender. Alles wird auf Ihrem Gerät verschlüsselt, bevor es gesendet wird, und nur Ihre Geräte und Ihr Wiederherstellungscode können es öffnen.",
    "it": "Attiva la sincronizzazione, scansiona un codice con il telefono o scrivilo su un altro computer, e tutti mostrano lo stesso calendario. Tutto viene cifrato sul tuo dispositivo prima dell'invio, e solo i tuoi dispositivi e il tuo codice di recupero possono aprirlo.",
    "pt": "Ative a sincronização, escaneie um código com o celular ou digite-o em outro computador, e todos mostram o mesmo calendário. Tudo é criptografado no seu dispositivo antes do envio, e só os seus dispositivos e o seu código de recuperação podem abrir.",
    "nb": "Slå på synkronisering, skann en kode med telefonen eller skriv den inn på en annen datamaskin, og alle viser den samme kalenderen. Alt krypteres på enheten din før det sendes, og bare enhetene dine og gjenopprettingskoden din kan åpne det.",
    "sv": "Slå på synkroniseringen, skanna en kod med mobilen eller skriv in den på en annan dator, så visar alla samma kalender. Allt krypteras på din enhet innan det skickas, och bara dina enheter och din återställningskod kan öppna det.",
    "pl": "Włącz synchronizację, zeskanuj kod telefonem albo wpisz go na innym komputerze, a wszystkie pokażą ten sam kalendarz. Wszystko jest szyfrowane na twoim urządzeniu przed wysłaniem, a otworzyć to mogą tylko twoje urządzenia i twój kod odzyskiwania.",
    "cs": "Zapněte synchronizaci, naskenujte kód telefonem nebo ho napište na jiném počítači a všude uvidíte stejný kalendář. Vše se před odesláním zašifruje ve vašem zařízení a otevřít to mohou jen vaše zařízení a váš kód pro obnovení.",
    "hu": "Kapcsolja be a szinkronizálást, olvasson be egy kódot a telefonjával, vagy írja be egy másik számítógépen, és mindegyik ugyanazt a naptárat mutatja. Minden titkosítva van az eszközén, mielőtt elküldené, és csak az eszközei és a helyreállítási kódja tudja megnyitni.",
    "sl": "Vklopi sinhronizacijo, s telefonom skeniraj kodo ali jo vpiši v drugem računalniku, in povsod bo isti koledar. Vse se šifrira v tvoji napravi, preden se pošlje, odprejo pa lahko samo tvoje naprave in tvoja obnovitvena koda.",
    "tr": "Senkronizasyonu açın, telefonunuzla bir kod tarayın ya da kodu başka bir bilgisayarda yazın; hepsi aynı takvimi gösterir. Her şey gönderilmeden önce cihazınızda şifrelenir ve onu yalnızca cihazlarınız ve kurtarma kodunuz açabilir.",
    "ru": "Включите синхронизацию, отсканируйте код телефоном или введите его на другом компьютере, и везде будет один и тот же календарь. Всё шифруется на вашем устройстве до отправки, и открыть это могут только ваши устройства и ваш код восстановления.",
    "uk": "Увімкніть синхронізацію, відскануйте код телефоном або введіть його на іншому комп'ютері, і всюди буде той самий календар. Усе шифрується на вашому пристрої перед надсиланням, і відкрити це можуть лише ваші пристрої та ваш код відновлення.",
    "kk": "Синхрондауды қосып, кодты телефонмен сканерлеңіз не басқа компьютерде теріңіз, сонда бәрінде бірдей күнтізбе болады. Бәрі жіберілмей тұрып құрылғыңызда шифрланады, оны тек құрылғыларыңыз бен қалпына келтіру кодыңыз аша алады.",
    "vi": "Bật đồng bộ, quét mã bằng điện thoại hoặc nhập mã trên máy tính khác, và mọi máy đều hiện cùng một lịch. Mọi thứ được mã hóa trên thiết bị của bạn trước khi gửi đi, và chỉ các thiết bị và mã khôi phục của bạn mới mở được.",
    "id": "Aktifkan sinkronisasi, pindai kode dengan ponsel atau ketik di komputer lain, dan semuanya menampilkan kalender yang sama. Semuanya dienkripsi di perangkat Anda sebelum dikirim, dan hanya perangkat serta kode pemulihan Anda yang dapat membukanya.",
    "ja": "同期をオンにして、スマートフォンでコードを読み取るか、別のパソコンで入力すると、すべてのデバイスに同じカレンダーが表示されます。すべて送信前にデバイス上で暗号化され、開けるのはあなたのデバイスと復元コードだけです。",
    "ko": "동기화를 켜고 휴대폰으로 코드를 스캔하거나 다른 컴퓨터에서 입력하면, 모든 기기에 같은 캘린더가 나타납니다. 모든 내용은 보내기 전에 기기에서 암호화되고, 사용자의 기기와 복구 코드로만 열 수 있습니다.",
    "zh-CN": "打开同步，用手机扫描代码，或在另一台电脑上输入代码，所有设备就会显示相同的日历。所有内容在发送前都会在您的设备上加密，只有您的设备和恢复码能打开。",
    "zh-TW": "開啟同步，用手機掃描代碼，或在另一部電腦上輸入代碼，所有裝置就會顯示相同的行事曆。所有內容在傳送前都會在您的裝置上加密，只有您的裝置和復原碼能打開。",
    "bn": "সিঙ্ক চালু করুন, ফোন দিয়ে একটি কোড স্ক্যান করুন বা অন্য কম্পিউটারে লিখুন, আর সব জায়গায় একই ক্যালেন্ডার দেখা যাবে। পাঠানোর আগেই সবকিছু আপনার ডিভাইসে এনক্রিপ্ট হয়, আর শুধু আপনার ডিভাইস ও রিকভারি কোড সেটি খুলতে পারে।",
    "hi": "सिंक चालू करें, फ़ोन से कोड स्कैन करें या उसे दूसरे कंप्यूटर पर लिखें, और सब पर वही कैलेंडर दिखता है। भेजने से पहले सब कुछ आपके डिवाइस पर एन्क्रिप्ट होता है, और उसे सिर्फ़ आपके डिवाइस और आपका रिकवरी कोड खोल सकते हैं।",
    "ar": "شغّل المزامنة، وامسح رمزًا بهاتفك أو اكتبه على كمبيوتر آخر، فتعرض كلها التقويم نفسه. يُشفَّر كل شيء على جهازك قبل إرساله، ولا يستطيع فتحه إلا أجهزتك ورمز الاسترداد.",
    "he": "מפעילים סנכרון, סורקים קוד בטלפון או מקלידים אותו במחשב אחר, וכולם מציגים את אותו לוח שנה. הכול מוצפן במכשיר שלך לפני השליחה, ורק המכשירים שלך וקוד השחזור שלך יכולים לפתוח אותו.",
    "fa": "همگام‌سازی را روشن کنید، با گوشی کدی را اسکن کنید یا آن را روی رایانه دیگری بنویسید، و همه آن‌ها همان تقویم را نشان می‌دهند. همه‌چیز پیش از فرستادن روی دستگاه شما رمزگذاری می‌شود و فقط دستگاه‌های شما و کد بازیابی‌تان می‌توانند آن را باز کنند.",
    "ur": "مطابقت پذیری آن کریں، فون سے کوڈ اسکین کریں یا اسے کسی اور کمپیوٹر پر لکھیں، اور سب پر وہی کیلنڈر نظر آتا ہے۔ بھیجنے سے پہلے سب کچھ آپ کی ڈیوائس پر انکرپٹ ہوتا ہے، اور اسے صرف آپ کی ڈیوائسز اور آپ کا ریکوری کوڈ کھول سکتے ہیں۔"
  };
  Object.keys(sync).forEach(function (locale) { if (I18N[locale]) I18N[locale].and_sync = sync[locale]; });

  // What stands after "Killendar | " in the title of the front page and of the privacy page. The other pages use their menu words.
  var titles = {
    "es": ["Calendario cifrado gratuito", "Privacidad"],
    "fr": ["Calendrier chiffré gratuit", "Confidentialité"],
    "de": ["Kostenloser verschlüsselter Kalender", "Datenschutz"],
    "it": ["Calendario cifrato gratuito", "Privacy"],
    "pt": ["Calendário criptografado gratuito", "Privacidade"],
    "nb": ["Gratis kryptert kalender", "Personvern"],
    "sv": ["Gratis krypterad kalender", "Integritet"],
    "pl": ["Darmowy szyfrowany kalendarz", "Prywatność"],
    "cs": ["Bezplatný šifrovaný kalendář", "Soukromí"],
    "hu": ["Ingyenes titkosított naptár", "Adatvédelem"],
    "sl": ["Brezplačen šifriran koledar", "Zasebnost"],
    "tr": ["Ücretsiz şifreli takvim", "Gizlilik"],
    "ru": ["Бесплатный зашифрованный календарь", "Конфиденциальность"],
    "uk": ["Безкоштовний зашифрований календар", "Конфіденційність"],
    "kk": ["Тегін шифрланған күнтізбе", "Құпиялық"],
    "vi": ["Lịch mã hóa miễn phí", "Quyền riêng tư"],
    "id": ["Kalender terenkripsi gratis", "Privasi"],
    "ja": ["無料の暗号化カレンダー", "プライバシー"],
    "ko": ["무료 암호화 캘린더", "개인정보"],
    "zh-CN": ["免费加密日历", "隐私"],
    "zh-TW": ["免費加密行事曆", "隱私權"],
    "bn": ["বিনামূল্যের এনক্রিপ্টেড ক্যালেন্ডার", "গোপনীয়তা"],
    "hi": ["मुफ़्त एन्क्रिप्टेड कैलेंडर", "गोपनीयता"],
    "ar": ["تقويم مشفّر مجاني", "الخصوصية"],
    "he": ["לוח שנה מוצפן בחינם", "פרטיות"],
    "fa": ["تقویم رمزگذاری‌شده‌ی رایگان", "حریم خصوصی"],
    "ur": ["مفت انکرپٹڈ کیلنڈر", "رازداری"]
  };
  Object.keys(titles).forEach(function (locale) {
    if (!I18N[locale]) return;
    I18N[locale].title_home = titles[locale][0];
    I18N[locale].title_privacy = titles[locale][1];
  });
}());
