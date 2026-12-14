"""What a few texts say on Linux where the Windows app names Windows. translate.py puts them into the language files it writes.
A language or a text that is missing here stops the build."""
import re

# Only the system's name changes in these.
NAMED=('Str_Imp_PvZone','Str_Status_ImportZone','Str_About_DiagnosticsHint')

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
 'pl-PL':('Zgodnie z systemem','Z ekranem','Blokuj razem z ekranem','Uruchamiaj po zalogowaniu'),
 'pt-BR':('Seguir o sistema','Com a tela','Bloquear com a tela','Iniciar ao entrar na sessão'),
 'ru-RU':('Как в системе','С экраном','Блокировать вместе с экраном','Запускать при входе в систему'),
 'sl-SI':('Uporabi nastavitev sistema','Z zaslonom','Zakleni z zaslonom','Zaženi ob prijavi'),
 'sv-SE':('Följ systemet','Med skärmen','Lås när skärmen låses','Starta vid inloggning'),
 'tr-TR':('Sistemi izle','Ekranla birlikte','Ekran kilitlenince kilitle','Oturum açılınca başlat'),
 'uk-UA':('Як у системі','З екраном','Блокувати разом з екраном','Запускати під час входу в систему'),
 'ur-PK':('سسٹم کے مطابق','اسکرین کے ساتھ','اسکرین کے مقفل ہونے پر مقفل کریں','لاگ ان پر شروع کریں'),
 'vi-VN':('Theo hệ thống','Cùng màn hình','Khóa khi màn hình khóa','Khởi động khi đăng nhập'),
 'zh-CN':('跟随系统','随屏幕','随屏幕锁定','登录时启动'),
 'zh-TW':('跟隨系統','隨螢幕','隨螢幕鎖定','登入時啟動'),
}

def said(language,s):
    def put(key,change):
        nonlocal s
        s,n=re.subn(r'(x:Key="%s"[^>]*>)([^<]*)(?=<)'%key,lambda m:m.group(1)+change(m.group(2)),s)
        if n!=1: raise SystemExit('words: %s has %s %d times'%(language,key,n))
    for key,text in zip(KEYS,SAID[language]): put(key,lambda _,t=text:t)
    for key in NAMED: put(key,lambda t:t.replace('a Windowst','a Linuxot').replace('Windows','Linux'))
    return s
