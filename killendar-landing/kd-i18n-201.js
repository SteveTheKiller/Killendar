// Killendar 2.0.1: the notes under the Linux downloads, which now have the AppImage and the update check, in every language.
// The English text is in the pages. Load after kd-i18n-linux.js, whose older text it replaces, and before kd.js.
(function () {
  var keys = ["lin_dl_note", "lin_hand"];
  var remove = { "{apt}": "sudo apt remove killendar", "{dnf}": "sudo dnf remove killendar", "{zypper}": "sudo zypper remove killendar" };
  var texts = {
  "es": [
    "De 64 bits, para Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 y posteriores, sin necesidad de instalar .NET. El .deb y el .rpm se instalan en /opt/Killendar con una entrada de menú y el comando <code>killendar</code>; el AppImage y el .tar.gz se ejecutan desde donde los pongas.",
    "Killendar comprueba si hay versiones nuevas y el AppImage se actualiza solo. Los demás se actualizan a mano: instala un .deb o .rpm más reciente sobre el anterior, o descomprime un .tar.gz más reciente sobre la carpeta anterior. Para quitar un paquete usa {apt}, {dnf} o {zypper}."
  ],
  "fr": [
    "64 bits, pour Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 et les versions plus récentes, sans .NET à installer. Le .deb et le .rpm s'installent dans /opt/Killendar avec une entrée de menu et la commande <code>killendar</code> ; l'AppImage et le .tar.gz s'exécutent depuis l'endroit où vous les placez.",
    "Killendar vérifie si une nouvelle version existe, et l'AppImage se met à jour toute seule. Les autres se mettent à jour à la main : installez un .deb ou .rpm plus récent par-dessus l'ancien, ou décompressez un .tar.gz plus récent par-dessus l'ancien dossier. Pour supprimer un paquet, utilisez {apt}, {dnf} ou {zypper}."
  ],
  "de": [
    "64-Bit, für Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 und neuer, ohne dass .NET installiert werden muss. Das .deb und das .rpm werden in /opt/Killendar installiert, mit Menüeintrag und dem Befehl <code>killendar</code>; das AppImage und das .tar.gz laufen von dort, wo du sie ablegst.",
    "Killendar sucht nach neuen Versionen, und das AppImage aktualisiert sich selbst. Die anderen aktualisierst du von Hand: Installiere ein neueres .deb oder .rpm über das alte, oder entpacke ein neueres .tar.gz über den alten Ordner. Ein Paket entfernst du mit {apt}, {dnf} oder {zypper}."
  ],
  "cs": [
    "64bitové, pro Ubuntu 22.04, Debian 12, Fedoru, openSUSE Leap 16 a novější, bez nutnosti instalovat .NET. Balíčky .deb a .rpm se instalují do /opt/Killendar s položkou v nabídce a příkazem <code>killendar</code>; AppImage a .tar.gz se spouštějí odkudkoli, kam je uložíte.",
    "Killendar kontroluje nové verze a AppImage se aktualizuje sám. Ostatní se aktualizují ručně: nainstalujte novější .deb nebo .rpm přes starý, nebo rozbalte novější .tar.gz přes starou složku. Balíček odeberete příkazem {apt}, {dnf} nebo {zypper}."
  ],
  "tr": [
    "64 bit; Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 ve sonrası için, .NET kurmaya gerek yok. .deb ve .rpm, bir menü girdisi ve <code>killendar</code> komutuyla /opt/Killendar içine kurulur; AppImage ve .tar.gz, koyduğunuz yerden çalışır.",
    "Killendar yeni sürüm olup olmadığını denetler ve AppImage kendini günceller. Diğerleri elle güncellenir: daha yeni bir .deb veya .rpm dosyasını eskisinin üzerine kurun ya da daha yeni bir .tar.gz dosyasını eski klasörün üzerine açın. Bir paketi kaldırmak için {apt}, {dnf} veya {zypper} komutunu kullanın."
  ],
  "vi": [
    "Bản 64 bit, cho Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 trở lên, không cần cài .NET. Gói .deb và .rpm cài vào /opt/Killendar cùng một mục trong menu và lệnh <code>killendar</code>; AppImage và .tar.gz chạy từ bất kỳ nơi nào bạn đặt chúng.",
    "Killendar kiểm tra xem có phiên bản mới không, và AppImage tự cập nhật. Các bản còn lại cập nhật bằng tay: cài gói .deb hoặc .rpm mới hơn đè lên bản cũ, hoặc giải nén .tar.gz mới hơn đè lên thư mục cũ. Gỡ một gói bằng {apt}, {dnf} hoặc {zypper}."
  ],
  "ja": [
    "64 ビット版で、Ubuntu 22.04、Debian 12、Fedora、openSUSE Leap 16 以降に対応し、.NET のインストールは不要です。.deb と .rpm は /opt/Killendar にインストールされ、メニュー項目と <code>killendar</code> コマンドが追加されます。AppImage と .tar.gz は置いた場所からそのまま実行できます。",
    "Killendar は新しいバージョンがあるかどうかを確認し、AppImage は自動で更新されます。それ以外は手動で更新します。新しい .deb または .rpm を古いものの上からインストールするか、新しい .tar.gz を古いフォルダーの上に展開してください。パッケージの削除は {apt}、{dnf}、または {zypper} で行います。"
  ],
  "pl": [
    "64-bitowa, dla Ubuntu 22.04, Debiana 12, Fedory, openSUSE Leap 16 i nowszych, bez konieczności instalowania .NET. Pakiety .deb i .rpm instalują się w /opt/Killendar z wpisem w menu i poleceniem <code>killendar</code>; AppImage i .tar.gz uruchamiasz stamtąd, gdzie je zapiszesz.",
    "Killendar sprawdza, czy jest nowa wersja, a AppImage aktualizuje się sam. Pozostałe aktualizuje się ręcznie: zainstaluj nowszy pakiet .deb lub .rpm na starym albo rozpakuj nowszy .tar.gz na starym folderze. Pakiet usuniesz poleceniem {apt}, {dnf} lub {zypper}."
  ],
  "bn": [
    "৬৪-বিট, Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 ও তার পরের সংস্করণের জন্য, .NET ইনস্টল করতে হয় না। .deb ও .rpm একটি মেনু এন্ট্রি ও <code>killendar</code> কমান্ড সহ /opt/Killendar-এ ইনস্টল হয়; AppImage ও .tar.gz আপনি যেখানে রাখবেন সেখান থেকেই চলে।",
    "Killendar নতুন সংস্করণ আছে কি না পরীক্ষা করে, আর AppImage নিজে থেকেই আপডেট হয়। বাকিগুলো হাতে আপডেট করতে হয়: নতুন .deb বা .rpm পুরোনোটির ওপর ইনস্টল করুন, অথবা নতুন .tar.gz পুরোনো ফোল্ডারের ওপর আনপ্যাক করুন। প্যাকেজ সরাতে চাইলে {apt}, {dnf} বা {zypper} চালান।"
  ],
  "zh-CN": [
    "64 位，适用于 Ubuntu 22.04、Debian 12、Fedora、openSUSE Leap 16 及更高版本，无需安装 .NET。.deb 和 .rpm 安装在 /opt/Killendar，并添加菜单项和 <code>killendar</code> 命令；AppImage 和 .tar.gz 放在哪里就从哪里运行。",
    "Killendar 会检查是否有新版本，AppImage 会自行更新。其他文件需要手动更新：把较新的 .deb 或 .rpm 覆盖安装到旧版本上，或把较新的 .tar.gz 解压覆盖到旧文件夹上。使用 {apt}、{dnf} 或 {zypper} 卸载软件包。"
  ],
  "zh-TW": [
    "64 位元，適用於 Ubuntu 22.04、Debian 12、Fedora、openSUSE Leap 16 及更新版本，不需要安裝 .NET。.deb 和 .rpm 安裝在 /opt/Killendar，並加入選單項目與 <code>killendar</code> 指令；AppImage 和 .tar.gz 放在哪裡就從哪裡執行。",
    "Killendar 會檢查是否有新版本，AppImage 會自行更新。其他檔案需要手動更新：把較新的 .deb 或 .rpm 覆蓋安裝到舊版本上，或把較新的 .tar.gz 解壓縮覆蓋到舊資料夾上。使用 {apt}、{dnf} 或 {zypper} 解除安裝套件。"
  ],
  "hu": [
    "64 bites, Ubuntu 22.04-hez, Debian 12-höz, Fedorához, openSUSE Leap 16-hoz és újabbakhoz, .NET telepítése nélkül. A .deb és az .rpm az /opt/Killendar mappába települ menübejegyzéssel és a <code>killendar</code> paranccsal; az AppImage és a .tar.gz onnan fut, ahová teszed.",
    "A Killendar megnézi, van-e új verzió, az AppImage pedig magától frissül. A többit kézzel kell frissíteni: telepíts egy újabb .deb vagy .rpm csomagot a régi fölé, vagy csomagolj ki egy újabb .tar.gz fájlt a régi mappa fölé. Csomagot a(z) {apt}, {dnf} vagy {zypper} paranccsal lehet eltávolítani."
  ],
  "it": [
    "A 64 bit, per Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 e versioni successive, senza bisogno di installare .NET. Il .deb e l'.rpm si installano in /opt/Killendar con una voce di menu e il comando <code>killendar</code>; l'AppImage e il .tar.gz funzionano da dove li metti.",
    "Killendar controlla se ci sono nuove versioni e l'AppImage si aggiorna da sola. Gli altri si aggiornano a mano: installa un .deb o .rpm più recente sopra il vecchio, oppure decomprimi un .tar.gz più recente sopra la vecchia cartella. Rimuovi un pacchetto con {apt}, {dnf} o {zypper}."
  ],
  "ru": [
    "64-разрядная версия для Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 и новее, устанавливать .NET не нужно. Пакеты .deb и .rpm устанавливаются в /opt/Killendar, добавляют пункт меню и команду <code>killendar</code>; AppImage и .tar.gz запускаются из той папки, куда вы их положили.",
    "Killendar проверяет, вышла ли новая версия, а AppImage обновляется сам. Остальные обновляются вручную: установите новый .deb или .rpm поверх старого либо распакуйте новый .tar.gz поверх старой папки. Удалить пакет можно командой {apt}, {dnf} или {zypper}."
  ],
  "uk": [
    "64-розрядна версія для Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 і новіших, встановлювати .NET не потрібно. Пакети .deb і .rpm встановлюються в /opt/Killendar, додають пункт меню та команду <code>killendar</code>; AppImage і .tar.gz запускаються з тієї теки, куди ви їх покладете.",
    "Killendar перевіряє, чи вийшла нова версія, а AppImage оновлюється сам. Решта оновлюється вручну: встановіть новіший .deb або .rpm поверх старого або розпакуйте новіший .tar.gz поверх старої теки. Видалити пакет можна командою {apt}, {dnf} або {zypper}."
  ],
  "nb": [
    "64-bits, for Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 og nyere, uten at .NET må installeres. .deb og .rpm installeres i /opt/Killendar med et menyvalg og kommandoen <code>killendar</code>; AppImage og .tar.gz kjører fra der du legger dem.",
    "Killendar ser etter nye versjoner, og AppImage oppdaterer seg selv. De andre oppdateres for hånd: installer en nyere .deb eller .rpm over den gamle, eller pakk ut en nyere .tar.gz over den gamle mappen. Fjern en pakke med {apt}, {dnf} eller {zypper}."
  ],
  "pt": [
    "De 64 bits, para Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 e mais recentes, sem precisar instalar o .NET. O .deb e o .rpm são instalados em /opt/Killendar com uma entrada de menu e o comando <code>killendar</code>; o AppImage e o .tar.gz rodam de onde você os colocar.",
    "O Killendar verifica se há versões novas, e o AppImage se atualiza sozinho. Os outros são atualizados à mão: instale um .deb ou .rpm mais novo sobre o antigo, ou descompacte um .tar.gz mais novo sobre a pasta antiga. Remova um pacote com {apt}, {dnf} ou {zypper}."
  ],
  "kk": [
    "64 биттік, Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 және одан жаңа нұсқаларға арналған, .NET орнату қажет емес. .deb және .rpm /opt/Killendar ішіне орнатылады, мәзір элементі мен <code>killendar</code> пәрменін қосады; AppImage және .tar.gz өзіңіз қойған жерден іске қосылады.",
    "Killendar жаңа нұсқа шыққанын тексереді, ал AppImage өздігінен жаңартылады. Қалғандары қолмен жаңартылады: жаңа .deb немесе .rpm файлын ескісінің үстінен орнатыңыз немесе жаңа .tar.gz файлын ескі қалтаның үстіне шығарыңыз. Буманы жою үшін {apt}, {dnf} немесе {zypper} пәрменін қолданыңыз."
  ],
  "sl": [
    "64-bitna, za Ubuntu 22.04, Debian 12, Fedoro, openSUSE Leap 16 in novejše, namestitev .NET ni potrebna. Paketa .deb in .rpm se namestita v /opt/Killendar z vnosom v meniju in ukazom <code>killendar</code>; AppImage in .tar.gz tečeta iz mape, kamor ju shranite.",
    "Killendar preverja, ali je na voljo nova različica, AppImage pa se posodobi sam. Druge posodobite ročno: novejši .deb ali .rpm namestite čez starega ali pa razpakirajte novejši .tar.gz čez staro mapo. Paket odstranite z ukazom {apt}, {dnf} ali {zypper}."
  ],
  "sv": [
    "64-bitars, för Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 och senare, utan att .NET behöver installeras. .deb och .rpm installeras i /opt/Killendar med en menypost och kommandot <code>killendar</code>; AppImage och .tar.gz körs från den plats där du lägger dem.",
    "Killendar söker efter nya versioner, och AppImage uppdaterar sig själv. De andra uppdateras för hand: installera en nyare .deb eller .rpm över den gamla, eller packa upp en nyare .tar.gz över den gamla mappen. Ta bort ett paket med {apt}, {dnf} eller {zypper}."
  ],
  "ko": [
    "64비트이며 Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 이상을 지원하고, .NET은 따로 설치할 필요가 없습니다. .deb와 .rpm은 /opt/Killendar에 설치되고 메뉴 항목과 <code>killendar</code> 명령이 추가되며, AppImage와 .tar.gz는 둔 위치에서 바로 실행됩니다.",
    "Killendar는 새 버전이 있는지 확인하며, AppImage는 스스로 업데이트됩니다. 나머지는 직접 업데이트합니다. 새 .deb 또는 .rpm을 기존 버전 위에 설치하거나, 새 .tar.gz의 압축을 기존 폴더 위에 풀어 주세요. 패키지 제거는 {apt}, {dnf} 또는 {zypper}로 합니다."
  ],
  "ar": [
    "64 بت، لأنظمة Ubuntu 22.04 وDebian 12 وFedora وopenSUSE Leap 16 وما بعدها، دون الحاجة إلى تثبيت .NET. تُثبَّت حزمتا .deb و.rpm في /opt/Killendar مع عنصر في القائمة والأمر <code>killendar</code>؛ ويعمل ملفا AppImage و.tar.gz من المكان الذي تضعهما فيه.",
    "يتحقق Killendar من وجود إصدار جديد، ويحدّث ملف AppImage نفسه بنفسه. أما البقية فتُحدَّث يدويًا: ثبّت حزمة .deb أو .rpm أحدث فوق القديمة، أو فُكّ ضغط ملف .tar.gz أحدث فوق المجلد القديم. وأزل الحزمة بالأمر {apt} أو {dnf} أو {zypper}."
  ],
  "he": [
    "64 סיביות, עבור Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 ואילך, ללא צורך בהתקנת .NET. חבילות .deb ו-.rpm מותקנות ב-/opt/Killendar עם פריט בתפריט והפקודה <code>killendar</code>; קובצי ה-AppImage וה-.tar.gz רצים מהמקום שבו תניחו אותם.",
    "Killendar בודק אם יש גרסה חדשה, וקובץ ה-AppImage מתעדכן בעצמו. את האחרים מעדכנים ידנית: התקינו קובץ .deb או .rpm חדש יותר מעל הישן, או חלצו קובץ .tar.gz חדש יותר מעל התיקייה הישנה. להסרת חבילה הריצו {apt}, {dnf} או {zypper}."
  ],
  "fa": [
    "۶۴ بیتی، برای Ubuntu 22.04 و Debian 12 و Fedora و openSUSE Leap 16 و جدیدتر، بدون نیاز به نصب .NET. بسته‌های .deb و .rpm در /opt/Killendar نصب می‌شوند و یک ورودی منو و دستور <code>killendar</code> اضافه می‌کنند؛ AppImage و .tar.gz از همان جایی که بگذارید اجرا می‌شوند.",
    "برنامهٔ Killendar بررسی می‌کند که نسخهٔ جدیدی هست یا نه، و AppImage خودش به‌روز می‌شود. بقیه را دستی به‌روز کنید: یک .deb یا .rpm جدیدتر را روی نسخه قبلی نصب کنید، یا یک .tar.gz جدیدتر را روی پوشه قبلی باز کنید. برای حذف بسته از {apt}، {dnf} یا {zypper} استفاده کنید."
  ],
  "ur": [
    "64 بٹ، Ubuntu 22.04، Debian 12، Fedora، openSUSE Leap 16 اور نئے ورژنز کے لیے، .NET انسٹال کرنے کی ضرورت نہیں۔ .deb اور .rpm /opt/Killendar میں انسٹال ہوتے ہیں اور مینو انٹری اور <code>killendar</code> کمانڈ شامل کرتے ہیں؛ AppImage اور .tar.gz اسی جگہ سے چلتے ہیں جہاں آپ انہیں رکھیں۔",
    "ایپ Killendar نئے ورژن کی جانچ کرتی ہے، اور AppImage خود اپ ڈیٹ ہو جاتی ہے۔ باقی ہاتھ سے اپ ڈیٹ ہوتے ہیں: نیا .deb یا .rpm پرانے پر انسٹال کر دیں، یا نیا .tar.gz پرانے فولڈر پر کھول دیں۔ پیکیج ہٹانے کے لیے {apt}، {dnf} یا {zypper} چلائیں۔"
  ],
  "hi": [
    "64-बिट, Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 और नए वर्ज़न के लिए, .NET इंस्टॉल करने की ज़रूरत नहीं। .deb और .rpm /opt/Killendar में इंस्टॉल होते हैं और एक मेन्यू एंट्री तथा <code>killendar</code> कमांड जोड़ते हैं; AppImage और .tar.gz उसी जगह से चलते हैं जहाँ आप उन्हें रखें।",
    "Killendar नए वर्ज़न की जाँच करता है, और AppImage खुद अपडेट हो जाता है। बाकी को हाथ से अपडेट करें: नया .deb या .rpm पुराने के ऊपर इंस्टॉल करें, या नया .tar.gz पुराने फ़ोल्डर के ऊपर खोल दें। पैकेज हटाने के लिए {apt}, {dnf} या {zypper} चलाएँ।"
  ],
  "id": [
    "64-bit, untuk Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16, dan yang lebih baru, tanpa perlu menginstal .NET. Paket .deb dan .rpm diinstal di /opt/Killendar dengan entri menu dan perintah <code>killendar</code>; AppImage dan .tar.gz berjalan dari mana pun Anda menaruhnya.",
    "Killendar memeriksa apakah ada versi baru, dan AppImage memperbarui dirinya sendiri. Yang lain diperbarui secara manual: instal .deb atau .rpm yang lebih baru di atas yang lama, atau ekstrak .tar.gz yang lebih baru di atas folder lama. Hapus paket dengan {apt}, {dnf}, atau {zypper}."
  ]
  };
  Object.keys(texts).forEach(function (locale) {
    if (!I18N[locale]) return;
    keys.forEach(function (key, i) {
      I18N[locale][key] = texts[locale][i].replace(/\{\w+\}/g, function (name) { return "<code>" + remove[name] + "</code>"; });
    });
  });

  // The Install row of the technical page lists the packages. The AppImage goes in after the .rpm.
  var appImage = { "es": ", un ", "fr": ", une ", "de": ", ein ", "it": ", un'", "pt": ", um ", "nb": ", en ", "sv": ", en ", "tr": ", bir ",
    "ja": "、", "zh-CN": "、", "zh-TW": "、", "ar": " أو ", "fa": "، ", "ur": "، " };
  Object.keys(texts).forEach(function (locale) {
    if (I18N[locale]) I18N[locale].tk_83 = I18N[locale].tk_83.replace(".rpm", ".rpm" + (appImage[locale] || ", ") + "AppImage");
  });
}());
