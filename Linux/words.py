"""What a few texts say on Linux where the Windows app names Windows. translate.py puts them into the language files it writes.
A language or a text that is missing here stops the build."""
import re

# Only the system's name changes in these.
NAMED=('Str_Imp_PvZone','Str_Status_ImportZone','Str_About_DiagnosticsHint')

# The program's file has no .exe here.
PROGRAM=('Str_Menu_PortableDataFolder','Str_TT_PortableFolder')

KEYS=('Str_Date_FollowWindows','Str_Card_ShownWithWindows','Str_Lock_WithWindows','Str_About_StartWithWindows')
SAID={
 'ar':('اتباع النظام','مع الشاشة','القفل عند قفل الشاشة','التشغيل عند تسجيل الدخول'),
 'bn':('সিস্টেম অনুসরণ করুন','স্ক্রিনের সাথে','স্ক্রিন লক হলে লক করুন','লগইন করলে চালু করুন'),
 'cs-CZ':('Podle systému','S obrazovkou','Zamknout se zámkem obrazovky','Spouštět po přihlášení'),
 'de-DE':('Dem System folgen','Mit dem Bildschirm','Mit dem Bildschirm sperren','Beim Anmelden starten'),
 'en-US':('Follow the system','With the screen','Lock when the screen locks','Start at login'),
 'es':('Seguir el sistema','Con la pantalla','Bloquear al bloquear la pantalla','Iniciar al iniciar sesión'),
 'fa-IR':('پیروی از سیستم','همراه با صفحه','قفل شدن همراه با قفل صفحه','اجرا هنگام ورود به سیستم'),
 'fr-FR':('Suivre le système','Avec l’écran','Verrouiller avec l’écran','Lancer à l’ouverture de session'),
 'he-IL':('לפי המערכת','עם המסך','נעילה כשהמסך ננעל','הפעלה בכניסה למערכת'),
 'hi-IN':('सिस्टम के अनुसार','स्क्रीन के साथ','स्क्रीन लॉक होने पर लॉक करें','लॉगिन पर शुरू करें'),
 'hu-HU':('Kövesse a rendszert','A képernyővel','Zárolás a képernyő zárolásakor','Indítás bejelentkezéskor'),
 'id-ID':('Ikuti sistem','Bersama layar','Kunci saat layar terkunci','Mulai saat login'),
 'it-IT':('Segui il sistema','Con lo schermo','Blocca con lo schermo','Avvia all\'accesso'),
 'ja-JP':('システムに合わせる','画面と連動','画面のロック時にロック','ログイン時に起動する'),
 'kk-KZ':('Жүйе бойынша','Экранмен бірге','Экран құлыпталғанда құлыптау','Жүйеге кіргенде іске қосу'),
 'ko-KR':('시스템 설정 따르기','화면과 함께','화면이 잠길 때 잠그기','로그인 시 실행'),
 'nb-NO':('Følg systemet','Med skjermen','Lås når skjermen låses','Start ved innlogging'),
 'nl-NL':('Systeem volgen','Met het scherm','Vergrendelen als het scherm vergrendelt','Starten bij aanmelden'),
 'pl-PL':('Zgodnie z systemem','Z ekranem','Blokuj razem z ekranem','Uruchamiaj po zalogowaniu'),
 'pt-BR':('Seguir o sistema','Com a tela','Bloquear com a tela','Iniciar ao entrar na sessão'),
 'ru-RU':('Как в системе','С экраном','Блокировать вместе с экраном','Запускать при входе в систему'),
 'sl-SI':('Uporabi nastavitev sistema','Z zaslonom','Zakleni z zaslonom','Zaženi ob prijavi'),
 'sv-SE':('Följ systemet','Med skärmen','Lås när skärmen låses','Starta vid inloggning'),
 'th-TH':('ตามระบบ','พร้อมหน้าจอ','ล็อกเมื่อหน้าจอล็อก','เริ่มเมื่อเข้าสู่ระบบ'),
 'tr-TR':('Sistemi izle','Ekranla birlikte','Ekran kilitlenince kilitle','Oturum açılınca başlat'),
 'uk-UA':('Як у системі','З екраном','Блокувати разом з екраном','Запускати під час входу в систему'),
 'ur-PK':('سسٹم کے مطابق','اسکرین کے ساتھ','اسکرین کے مقفل ہونے پر مقفل کریں','لاگ ان پر شروع کریں'),
 'vi-VN':('Theo hệ thống','Cùng màn hình','Khóa khi màn hình khóa','Khởi động khi đăng nhập'),
 'zh-CN':('跟随系统','随屏幕','随屏幕锁定','登录时启动'),
 'zh-TW':('跟隨系統','隨螢幕','隨螢幕鎖定','登入時啟動'),
}

# GNOME has no tray, so closing to one is named for what it does there too.
RUNNING_KEYS=('Str_About_CloseToTray','Str_About_CloseToTrayHint')
RUNNING={
 'ar':('الاستمرار في العمل بعد الإغلاق','يبقى التطبيق قيد التشغيل بعد إغلاق النافذة، فتصل التذكيرات. افتحه مرة أخرى لإظهار النافذة.'),
 'bn':('বন্ধ করার পরেও চালু রাখুন','উইন্ডো বন্ধ করলেও অ্যাপটি চলতে থাকে, তাই রিমাইন্ডার আসে। উইন্ডো ফেরাতে অ্যাপটি আবার খুলুন।'),
 'cs-CZ':('Po zavření nechat běžet','Po zavření okna aplikace běží dál, takže připomenutí přicházejí. Okno vrátíte opětovným spuštěním aplikace.'),
 'de-DE':('Nach dem Schließen weiterlaufen','Die App läuft nach dem Schließen des Fensters weiter, damit Erinnerungen ankommen. Öffne sie erneut, um das Fenster zurückzuholen.'),
 'en-US':('Keep running after closing','Closing the window keeps the app running, so reminders still arrive. Open it again to bring the window back.'),
 'es':('Seguir en ejecución al cerrar','Al cerrar la ventana, la aplicación sigue en ejecución y los recordatorios llegan. Ábrela de nuevo para recuperar la ventana.'),
 'fa-IR':('ادامه اجرا پس از بستن','با بستن پنجره، برنامه در حال اجرا می‌ماند تا یادآورها برسند. برای بازگرداندن پنجره، برنامه را دوباره باز کنید.'),
 'fr-FR':('Rester actif après la fermeture','Fermer la fenêtre laisse l’application active, et les rappels arrivent toujours. Rouvrez-la pour retrouver la fenêtre.'),
 'he-IL':('להמשיך לפעול אחרי הסגירה','סגירת החלון משאירה את האפליקציה פועלת, כך שהתזכורות ממשיכות להגיע. פתיחה חוזרת שלה מחזירה את החלון.'),
 'hi-IN':('बंद करने के बाद भी चालू रखें','विंडो बंद करने पर भी ऐप चलता रहता है, ताकि रिमाइंडर आते रहें। विंडो वापस लाने के लिए ऐप को फिर से खोलें।'),
 'hu-HU':('Bezárás után is fusson','Az ablak bezárása után az alkalmazás tovább fut, így az emlékeztetők megérkeznek. Az ablakot az alkalmazás újbóli megnyitása hozza vissza.'),
 'id-ID':('Tetap berjalan setelah ditutup','Menutup jendela membuat aplikasi tetap berjalan, sehingga pengingat tetap muncul. Buka lagi aplikasinya untuk menampilkan jendela.'),
 'it-IT':('Resta in esecuzione dopo la chiusura','Chiudendo la finestra l\'app resta in esecuzione e i promemoria continuano ad arrivare. Aprila di nuovo per riavere la finestra.'),
 'ja-JP':('閉じても実行を続ける','ウィンドウを閉じてもアプリは実行を続け、リマインダーが届きます。もう一度開くとウィンドウが戻ります。'),
 'kk-KZ':('Жапқаннан кейін де жұмыс істей беру','Терезені жапқанда қолданба жұмысын жалғастырады, сондықтан еске салғыштар келе береді. Терезені қайтару үшін қолданбаны қайта ашыңыз.'),
 'ko-KR':('닫은 후에도 계속 실행','창을 닫아도 앱이 계속 실행되어 미리 알림이 옵니다. 앱을 다시 열면 창이 돌아옵니다.'),
 'nb-NO':('Fortsett å kjøre etter lukking','Appen fortsetter å kjøre når du lukker vinduet, så påminnelser fortsatt kommer. Åpne den igjen for å få vinduet tilbake.'),
 'nl-NL':('Actief blijven na sluiten','De app blijft actief als je het venster sluit, zodat herinneringen blijven komen. Open hem opnieuw om het venster terug te halen.'),
 'pl-PL':('Działaj dalej po zamknięciu','Po zamknięciu okna aplikacja działa dalej, więc przypomnienia nadal przychodzą. Otwórz ją ponownie, aby przywrócić okno.'),
 'pt-BR':('Continuar em execução ao fechar','Ao fechar a janela, o aplicativo continua em execução e os lembretes chegam. Abra-o de novo para trazer a janela de volta.'),
 'ru-RU':('Продолжать работу после закрытия','После закрытия окна приложение продолжает работать, и напоминания приходят. Чтобы вернуть окно, откройте приложение снова.'),
 'sl-SI':('Po zaprtju naj teče naprej','Po zaprtju okna program teče naprej, zato opomniki še prihajajo. Okno vrnete tako, da program znova odprete.'),
 'sv-SE':('Fortsätt köra efter stängning','Appen fortsätter att köras när du stänger fönstret, så påminnelser kommer fram. Öppna den igen för att få tillbaka fönstret.'),
 'th-TH':('ทำงานต่อหลังจากปิด','เมื่อปิดหน้าต่าง แอปจะยังทำงานต่อ การเตือนจึงยังมาถึง เปิดแอปอีกครั้งเพื่อเรียกหน้าต่างกลับมา'),
 'tr-TR':('Kapattıktan sonra çalışmaya devam et','Pencereyi kapatınca uygulama çalışmaya devam eder, böylece anımsatıcılar gelir. Pencereyi geri getirmek için uygulamayı yeniden açın.'),
 'uk-UA':('Продовжувати роботу після закриття','Після закриття вікна застосунок працює далі, і нагадування надходять. Щоб повернути вікно, відкрийте застосунок знову.'),
 'ur-PK':('بند کرنے کے بعد بھی چلتا رہے','ونڈو بند کرنے پر بھی ایپ چلتی رہتی ہے، اس لیے یاد دہانیاں آتی رہتی ہیں۔ ونڈو واپس لانے کے لیے ایپ دوبارہ کھولیں۔'),
 'vi-VN':('Tiếp tục chạy sau khi đóng','Đóng cửa sổ thì ứng dụng vẫn chạy nên lời nhắc vẫn đến. Mở lại ứng dụng để hiện lại cửa sổ.'),
 'zh-CN':('关闭后继续运行','关闭窗口后应用会继续运行，提醒仍会送达。再次打开应用即可恢复窗口。'),
 'zh-TW':('關閉後繼續執行','關閉視窗後應用程式會繼續執行，提醒仍會送達。再次開啟應用程式即可恢復視窗。'),
}

# Every desktop has its own file manager, so the Killendars window's card names none.
FOLDER_KEYS=('Str_Ctx_Reveal','Str_Card_ShownExplorer','Str_TT_CopyFile')
FOLDER={
 'ar':('إظهار في المجلد','المجلد','وضع الملف في الحافظة، جاهزًا للصقه في مجلد أو في رسالة بريد'),
 'bn':('ফোল্ডারে দেখান','ফোল্ডার','ফাইলটি ক্লিপবোর্ডে রাখে, কোনো ফোল্ডার বা ইমেলে পেস্ট করার জন্য তৈরি'),
 'cs-CZ':('Zobrazit ve složce','Složka','Vloží soubor do schránky, připravený vložit do složky nebo e-mailu'),
 'de-DE':('Im Ordner anzeigen','Ordner','Legt die Datei in die Zwischenablage, bereit zum Einfügen in einen Ordner oder eine E-Mail'),
 'en-US':('Show in folder','Folder','Put the file on the clipboard, ready to paste into a folder or an email'),
 'es':('Mostrar en la carpeta','Carpeta','Copia el archivo al portapapeles, listo para pegar en una carpeta o en un correo'),
 'fa-IR':('نمایش در پوشه','پوشه','فایل را در کلیپ‌بورد قرار دهید تا در یک پوشه یا یک ایمیل جای‌گذاری شود'),
 'fr-FR':('Afficher dans le dossier','Dossier','Place le fichier dans le presse-papiers, prêt à coller dans un dossier ou un e-mail'),
 'he-IL':('הצגה בתיקייה','תיקייה','הצבת הקובץ בלוח, מוכן להדבקה בתיקייה או בהודעת דוא״ל'),
 'hi-IN':('फोल्डर में दिखाएँ','फोल्डर','फ़ाइल को क्लिपबोर्ड पर रखें, किसी फोल्डर या ईमेल में पेस्ट करने के लिए तैयार'),
 'hu-HU':('Megjelenítés a mappában','Mappa','A fájlt a vágólapra teszi, hogy beilleszthesse egy mappába vagy egy e-mailbe'),
 'id-ID':('Tampilkan di folder','Folder','Taruh berkas di clipboard, siap ditempel ke folder atau email'),
 'it-IT':('Mostra nella cartella','Cartella','Metti il file negli appunti, pronto da incollare in una cartella o in una email'),
 'ja-JP':('フォルダーで表示','フォルダー','ファイルをクリップボードに入れ、フォルダーやメールに貼り付けられるようにします'),
 'kk-KZ':('Қалтада көрсету','Қалта','Файлды алмасу буферіне салу, қалтаға немесе хатқа қоюға дайын'),
 'ko-KR':('폴더에서 보기','폴더','폴더나 전자 메일에 붙여넣을 수 있도록 파일을 클립보드에 복사'),
 'nb-NO':('Vis i mappen','Mappe','Legg filen på utklippstavlen, klar til å limes inn i en mappe eller en e-post'),
 'nl-NL':('Tonen in map','Map','Het bestand op het klembord zetten, klaar om in een map of een e-mail te plakken'),
 'pl-PL':('Pokaż w folderze','Folder','Umieść plik w schowku, aby wkleić go do folderu lub wiadomości e-mail'),
 'pt-BR':('Mostrar na pasta','Pasta','Coloca o arquivo na área de transferência, pronto para colar em uma pasta ou em um email'),
 'ru-RU':('Показать в папке','Папка','Положить файл в буфер обмена, готовый к вставке в папку или в письмо'),
 'sl-SI':('Prikaži v mapi','Mapa','Kopiraj datoteko v odložišče za lepljenje v mapo ali e-poštno sporočilo'),
 'sv-SE':('Visa i mappen','Mapp','Lägg filen i Urklipp, redo att klistras in i en mapp eller ett e-postmeddelande'),
 'th-TH':('แสดงในโฟลเดอร์','โฟลเดอร์','ใส่ไฟล์ลงในคลิปบอร์ด พร้อมวางในโฟลเดอร์หรืออีเมล'),
 'tr-TR':('Klasörde göster','Klasör','Dosyayı panoya koyar; bir klasöre veya bir e-postaya yapıştırmaya hazır'),
 'uk-UA':('Показати в папці','Папка','Помістити файл у буфер обміну, щоб вставити його в папку або лист'),
 'ur-PK':('فولڈر میں دکھائیں','فولڈر','فائل کو کلپ بورڈ پر رکھیں، کسی فولڈر یا ای میل میں چسپاں کرنے کے لیے تیار'),
 'vi-VN':('Hiển thị trong thư mục','Thư mục','Đặt tệp vào bảng tạm để dán vào một thư mục hoặc email'),
 'zh-CN':('在文件夹中显示','文件夹','把文件放到剪贴板，可直接粘贴到文件夹或邮件中'),
 'zh-TW':('在資料夾中顯示','資料夾','把檔案放到剪貼簿，可直接貼到資料夾或電子郵件中'),
}

def said(language,s):
    def put(key,change):
        nonlocal s
        s,n=re.subn(r'(x:Key="%s"[^>]*>)([^<]*)(?=<)'%key,lambda m:m.group(1)+change(m.group(2)),s)
        if n!=1: raise SystemExit('words: %s has %s %d times'%(language,key,n))
    for key,text in zip(KEYS,SAID[language]): put(key,lambda _,t=text:t)
    for key,text in zip(RUNNING_KEYS,RUNNING[language]): put(key,lambda _,t=text:t)
    for key,text in zip(FOLDER_KEYS,FOLDER[language]): put(key,lambda _,t=text:t)
    for key in PROGRAM: put(key,lambda t:t.replace('Killendar.exe','Killendar'))
    for key in NAMED: put(key,lambda t:t.replace('a Windowst','a Linuxot').replace('Windows','Linux'))
    return s
