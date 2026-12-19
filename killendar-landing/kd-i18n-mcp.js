// KillerMCP 2.0 on the MCP page, in every language. The English text is in mcp.html.
// Load after the other kd-i18n files and before kd.js.
(function () {
  var keys = ["mcp_linux", "kdm_tool_5_t", "kdm_tool_5_b"];
  var texts = {
  "es": [
      "KillerMCP también funciona en Linux de 64 bits. Allí detecta Killendar cuando se instala desde su paquete .deb o .rpm. Guardar la agenda como PDF o como nota requiere Windows. <a href=\"https://killertools.net/mcp\">Descargas y configuración para Linux</a>",
      "Guardar tu agenda",
      "Guardar la agenda como un PDF nuevo o como una nota en KillerNotes."
  ],
  "fr": [
      "KillerMCP fonctionne aussi sous Linux 64 bits. Il y détecte Killendar quand celui-ci est installé à partir de son paquet .deb ou .rpm. Enregistrer l'agenda en PDF ou en note nécessite Windows. <a href=\"https://killertools.net/mcp\">Téléchargements et installation pour Linux</a>",
      "Enregistrer votre agenda",
      "Enregistrer l'agenda comme nouveau PDF ou comme note dans KillerNotes."
  ],
  "de": [
      "KillerMCP läuft auch unter 64-Bit-Linux. Dort erkennt es Killendar, wenn Killendar aus seinem .deb- oder .rpm-Paket installiert ist. Das Speichern der Agenda als PDF oder als Notiz benötigt Windows. <a href=\"https://killertools.net/mcp\">Linux-Downloads und Einrichtung</a>",
      "Ihre Agenda speichern",
      "Die Agenda als neue PDF oder als Notiz in KillerNotes speichern."
  ],
  "cs": [
      "KillerMCP funguje také na 64bitovém systému Linux. Najde tam Killendar, pokud je Killendar nainstalován z balíčku .deb nebo .rpm. Uložení agendy jako PDF nebo jako poznámky vyžaduje Windows. <a href=\"https://killertools.net/mcp\">Stažení a nastavení pro Linux</a>",
      "Uložení agendy",
      "Uložení agendy jako nového PDF nebo jako poznámky v KillerNotes."
  ],
  "tr": [
      "KillerMCP, 64 bit Linux'ta da çalışır. Killendar kendi .deb veya .rpm paketinden kurulduğunda, orada Killendar'ı algılar. Ajandayı PDF veya not olarak kaydetmek Windows gerektirir. <a href=\"https://killertools.net/mcp\">Linux indirmeleri ve kurulum</a>",
      "Ajandanızı kaydedin",
      "Ajandayı yeni bir PDF olarak veya KillerNotes içinde bir not olarak kaydedin."
  ],
  "vi": [
      "KillerMCP cũng chạy trên Linux 64 bit. Trên đó, nó phát hiện Killendar khi Killendar được cài từ gói .deb hoặc .rpm của chính ứng dụng. Lưu lịch trình thành PDF hoặc ghi chú cần Windows. <a href=\"https://killertools.net/mcp\">Tải xuống và thiết lập cho Linux</a>",
      "Lưu lịch trình",
      "Lưu lịch trình thành PDF mới hoặc thành ghi chú trong KillerNotes."
  ],
  "ja": [
      "KillerMCP は 64 ビットの Linux でも動作します。Linux 上では、Killendar が .deb または .rpm パッケージからインストールされていれば、KillerMCP が Killendar を検出します。予定表を PDF またはノートとして保存するには Windows が必要です。<a href=\"https://killertools.net/mcp\">Linux 版のダウンロードとセットアップ</a>",
      "予定表を保存する",
      "予定表を新しい PDF として、または KillerNotes のノートとして保存します。"
  ],
  "pl": [
      "KillerMCP działa także w 64-bitowym systemie Linux. Wykrywa tam Killendar, gdy Killendar jest zainstalowany z pakietu .deb lub .rpm. Zapis planu jako PDF lub notatki wymaga systemu Windows. <a href=\"https://killertools.net/mcp\">Pobieranie i konfiguracja dla systemu Linux</a>",
      "Zapis planu",
      "Zapisz plan jako nowy PDF albo notatkę w KillerNotes."
  ],
  "bn": [
      "KillerMCP 64-বিট Linux-এও চলে। সেখানে Killendar যদি তার .deb বা .rpm প্যাকেজ থেকে ইনস্টল করা থাকে, তাহলে KillerMCP সেটি শনাক্ত করে। এজেন্ডা PDF বা নোট হিসেবে সংরক্ষণ করতে Windows লাগে। <a href=\"https://killertools.net/mcp\">Linux-এর ডাউনলোড ও সেটআপ</a>",
      "আপনার এজেন্ডা সংরক্ষণ",
      "এজেন্ডা নতুন PDF হিসেবে বা KillerNotes-এ নোট হিসেবে সংরক্ষণ করুন।"
  ],
  "zh-CN": [
      "KillerMCP 也可以在 64 位 Linux 上运行。当 Killendar 通过其 .deb 或 .rpm 软件包安装时，KillerMCP 会在那里检测到它。将日程保存为 PDF 或笔记需要 Windows。<a href=\"https://killertools.net/mcp\">Linux 下载与设置</a>",
      "保存日程",
      "将日程保存为新的 PDF，或保存为 KillerNotes 中的笔记。"
  ],
  "zh-TW": [
      "KillerMCP 也可以在 64 位元 Linux 上執行。當 Killendar 透過其 .deb 或 .rpm 套件安裝時，KillerMCP 會在那裡偵測到它。將行程儲存為 PDF 或筆記需要 Windows。<a href=\"https://killertools.net/mcp\">Linux 下載與設定</a>",
      "儲存行程",
      "將行程儲存為新的 PDF，或儲存為 KillerNotes 中的筆記。"
  ],
  "hu": [
      "A KillerMCP 64 bites Linuxon is fut. Ott felismeri a Killendart, ha a Killendar a saját .deb vagy .rpm csomagjából van telepítve. A napirend PDF-ként vagy jegyzetként való mentéséhez Windows szükséges. <a href=\"https://killertools.net/mcp\">Linuxos letöltések és beállítás</a>",
      "A napirend mentése",
      "A napirend mentése új PDF-ként vagy KillerNotes jegyzetként."
  ],
  "it": [
      "KillerMCP funziona anche su Linux a 64 bit. Lì rileva Killendar quando Killendar è installato dal suo pacchetto .deb o .rpm. Salvare l'agenda come PDF o come nota richiede Windows. <a href=\"https://killertools.net/mcp\">Download e configurazione per Linux</a>",
      "Salvare l'agenda",
      "Salvare l'agenda come nuovo PDF o come nota in KillerNotes."
  ],
  "ru": [
      "KillerMCP работает и в 64-разрядном Linux. Там он обнаруживает Killendar, если Killendar установлен из пакета .deb или .rpm. Для сохранения расписания в PDF или в заметку нужен Windows. <a href=\"https://killertools.net/mcp\">Загрузки и настройка для Linux</a>",
      "Сохранение расписания",
      "Сохраняйте расписание как новый PDF или как заметку в KillerNotes."
  ],
  "uk": [
      "KillerMCP працює також у 64-бітному Linux. Там він виявляє Killendar, якщо Killendar встановлено з пакета .deb або .rpm. Для збереження розкладу як PDF або нотатки потрібен Windows. <a href=\"https://killertools.net/mcp\">Завантаження та налаштування для Linux</a>",
      "Збереження розкладу",
      "Зберігайте розклад як новий PDF або як нотатку в KillerNotes."
  ],
  "nb": [
      "KillerMCP fungerer også på 64-bits Linux. Der finner det Killendar når Killendar er installert fra sin .deb- eller .rpm-pakke. Å lagre agendaen som PDF eller som notat krever Windows. <a href=\"https://killertools.net/mcp\">Linux-nedlastinger og oppsett</a>",
      "Lagre agendaen",
      "Lagre agendaen som en ny PDF eller som et notat i KillerNotes."
  ],
  "pt": [
      "O KillerMCP também funciona no Linux de 64 bits. Lá ele detecta o Killendar quando o Killendar é instalado pelo seu pacote .deb ou .rpm. Salvar a agenda como PDF ou como nota precisa do Windows. <a href=\"https://killertools.net/mcp\">Downloads e configuração para Linux</a>",
      "Salvar sua agenda",
      "Salvar a agenda como um novo PDF ou como uma nota no KillerNotes."
  ],
  "kk": [
      "KillerMCP 64 биттік Linux жүйесінде де жұмыс істейді. Killendar өзінің .deb немесе .rpm пакетінен орнатылған кезде, KillerMCP оны сол жерде анықтайды. Күн тәртібін PDF немесе жазба ретінде сақтау үшін Windows қажет. <a href=\"https://killertools.net/mcp\">Linux жүктеулері және баптау</a>",
      "Күн тәртібін сақтау",
      "Күн тәртібін жаңа PDF немесе KillerNotes ішінде жазба ретінде сақтау."
  ],
  "sl": [
      "KillerMCP deluje tudi v 64-bitnem sistemu Linux. Tam zazna Killendar, če je Killendar nameščen iz svojega paketa .deb ali .rpm. Za shranjevanje dnevnega reda kot PDF ali zapisek je potreben Windows. <a href=\"https://killertools.net/mcp\">Prenosi in nastavitev za Linux</a>",
      "Shrani dnevni red",
      "Shrani dnevni red kot nov PDF ali kot zapisek v KillerNotes."
  ],
  "sv": [
      "KillerMCP fungerar också på 64-bitars Linux. Där upptäcker det Killendar när Killendar är installerat från sitt .deb- eller .rpm-paket. Att spara agendan som PDF eller som anteckning kräver Windows. <a href=\"https://killertools.net/mcp\">Linux-nedladdningar och installation</a>",
      "Spara din agenda",
      "Spara agendan som en ny PDF eller som en anteckning i KillerNotes."
  ],
  "ko": [
      "KillerMCP는 64비트 Linux에서도 실행됩니다. 그곳에서는 Killendar가 .deb 또는 .rpm 패키지로 설치되어 있을 때 Killendar를 감지합니다. 일정 목록을 PDF나 메모로 저장하려면 Windows가 필요합니다. <a href=\"https://killertools.net/mcp\">Linux 다운로드 및 설정</a>",
      "일정 목록 저장",
      "일정 목록을 새 PDF 또는 KillerNotes의 메모로 저장합니다."
  ],
  "ar": [
      "يعمل KillerMCP أيضًا على Linux بنظام 64 بت. يكتشف KillerMCP هناك وجود Killendar عند تثبيته من حزمة <bdi dir='ltr'>.deb</bdi> أو <bdi dir='ltr'>.rpm</bdi> الخاصة به. يتطلب حفظ جدول الأعمال بصيغة PDF أو كملاحظة نظام Windows. <a href=\"https://killertools.net/mcp\">تنزيلات Linux وإعداده</a>",
      "حفظ جدول أعمالك",
      "احفظ جدول الأعمال كملف PDF جديد أو كملاحظة في KillerNotes."
  ],
  "he": [
      "KillerMCP פועל גם ב-Linux של 64 סיביות. הוא מזהה שם את Killendar כאשר Killendar מותקן מחבילת ה-<bdi dir='ltr'>.deb</bdi> או ה-<bdi dir='ltr'>.rpm</bdi> שלו. שמירת יומן הפגישות כ-PDF או כהערה דורשת Windows. <a href=\"https://killertools.net/mcp\">הורדות והגדרה ל-Linux</a>",
      "שמירת יומן הפגישות",
      "שמרו את יומן הפגישות כ-PDF חדש או כהערה ב-KillerNotes."
  ],
  "fa": [
      "KillerMCP روی Linux ۶۴ بیتی هم اجرا می‌شود. در آنجا Killendar را زمانی تشخیص می‌دهد که Killendar از بستهٔ <bdi dir='ltr'>.deb</bdi> یا <bdi dir='ltr'>.rpm</bdi> خودش نصب شده باشد. ذخیرهٔ دستور کار به‌صورت PDF یا یادداشت به Windows نیاز دارد. <a href=\"https://killertools.net/mcp\">دانلودها و راه‌اندازی برای Linux</a>",
      "ذخیره دستور کار",
      "دستور کار را به‌صورت PDF جدید یا یادداشتی در KillerNotes ذخیره کنید."
  ],
  "ur": [
      "KillerMCP 64 بٹ Linux پر بھی چلتا ہے۔ وہاں یہ Killendar کو اس وقت پہچان لیتا ہے جب Killendar اپنے <bdi dir='ltr'>.deb</bdi> یا <bdi dir='ltr'>.rpm</bdi> پیکیج سے انسٹال ہو۔ ایجنڈا کو PDF یا نوٹ کے طور پر محفوظ کرنے کے لیے Windows درکار ہے۔ <a href=\"https://killertools.net/mcp\">Linux کے لیے ڈاؤن لوڈز اور سیٹ اپ</a>",
      "اپنا ایجنڈا محفوظ کریں",
      "ایجنڈا کو نئی PDF یا KillerNotes میں نوٹ کے طور پر محفوظ کریں۔"
  ],
  "hi": [
      "KillerMCP 64-बिट Linux पर भी चलता है। वहाँ यह Killendar को तब पहचानता है जब Killendar अपने .deb या .rpm पैकेज से इंस्टॉल हो। एजेंडा को PDF या नोट के रूप में सहेजने के लिए Windows चाहिए। <a href=\"https://killertools.net/mcp\">Linux के लिए डाउनलोड और सेटअप</a>",
      "अपना एजेंडा सहेजें",
      "एजेंडा को नए PDF या KillerNotes में नोट के रूप में सहेजें।"
  ],
  "id": [
      "KillerMCP juga berjalan di Linux 64-bit. Di sana, KillerMCP mendeteksi Killendar saat Killendar dipasang dari paket .deb atau .rpm-nya. Menyimpan agenda sebagai PDF atau catatan memerlukan Windows. <a href=\"https://killertools.net/mcp\">Unduhan dan penyiapan untuk Linux</a>",
      "Simpan agenda Anda",
      "Simpan agenda sebagai PDF baru atau sebagai catatan di KillerNotes."
  ]
  };
  Object.keys(texts).forEach(function (locale) {
    if (!I18N[locale]) return;
    keys.forEach(function (key, i) { I18N[locale][key] = texts[locale][i]; });
  });
}());
