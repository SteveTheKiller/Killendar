// Killendar 2.1.0 has 30 languages and 13 themes. This changes the numbers in the older translations, whose texts say 28
// and 15, puts Bruised in place of Blood, Greed and Cyanotic, and names the Linux picture in every language.
// Load after the other kd-i18n files and before kd.js.
(function () {
  var words = {
    sv: [/tjugoåtta/g, "trettio"], sl: [/osemindvajset/g, "trideset"], vi: [/hai mươi tám/g, "ba mươi"], id: [/dua puluh delapan/g, "tiga puluh"],
    he: [/עשרים ושמונה/g, "שלושים"], fa: [/بیست و هشت/g, "سی"], ur: [/اٹھائیس/g, "تیس"], hi: [/अट्ठाईस/g, "तीस"], bn: [/২৮/g, "৩০"]
  };
  // The Linux tab's picture.
  var linux = {
    vi: "Chế độ xem tháng trên Linux, giao diện Ectoplasm", hu: "Havi nézet Linuxon, Ectoplasm téma", es: "Vista mensual en Linux, tema Ectoplasm",
    fr: "Vue mensuelle sous Linux, thème Ectoplasm", de: "Monatsansicht unter Linux, Design Ectoplasm", cs: "Měsíční zobrazení v Linuxu, motiv Ectoplasm",
    tr: "Linux'ta ay görünümü, Ectoplasm teması", ja: "Linux での月表示、Ectoplasm テーマ", pl: "Widok miesiąca w systemie Linux, motyw Ectoplasm",
    bn: "Linux-এ মাস ভিউ, Ectoplasm থিম", "zh-CN": "Linux 上的月视图，Ectoplasm 主题", "zh-TW": "Linux 上的月檢視，Ectoplasm 主題",
    it: "Vista mensile su Linux, tema Ectoplasm", ru: "Вид месяца в Linux, тема Ectoplasm", kk: "Linux жүйесіндегі ай көрінісі, Ectoplasm тақырыбы",
    uk: "Вигляд місяця в Linux, тема Ectoplasm", nb: "Månedsvisning på Linux, Ectoplasm-tema", pt: "Visualização mensal no Linux, tema Ectoplasm",
    sl: "Mesečni pogled v Linuxu, tema Ectoplasm", sv: "Månadsvy på Linux, temat Ectoplasm", ko: "Linux의 월 보기, Ectoplasm 테마",
    ar: "عرض الشهر على Linux بسمة Ectoplasm", fa: "نمای ماه در Linux، طرح زمینه Ectoplasm", he: "תצוגת חודש ב-Linux, ערכת נושא Ectoplasm",
    hi: "Linux पर माह दृश्य, Ectoplasm थीम", id: "Tampilan bulan di Linux, tema Ectoplasm", ur: "Linux پر ماہانہ منظر، Ectoplasm تھیم",
    nl: "Maandweergave op Linux, thema Ectoplasm", th: "มุมมองเดือนบน Linux ธีม Ectoplasm"
  };
  // Fifteen themes are thirteen, three more take accents, and the other nine are four. The themes have their English names here, and kd.js puts in the translated ones.
  var themes = {
    en: [["Fifteen", "Thirteen"], ["fifteen", "thirteen"], ["Polka and Exposure", "Polka, Exposure, Bruised, Mourning and Sepulchre"], ["other nine", "other four"]],
    vi: [["Mười lăm", "Mười ba"], ["mười lăm", "mười ba"], ["Polka và Exposure", "Polka, Exposure, Bruised, Mourning và Sepulchre"], ["chín giao diện", "bốn giao diện"]],
    hu: [["Tizenöt", "Tizenhárom"], ["tizenöt", "tizenhárom"], ["Polka és az Exposure", "Polka, az Exposure, a Bruised, a Mourning és a Sepulchre"], ["másik kilenc", "másik négy"]],
    es: [["Quince", "Trece"], ["quince", "trece"], ["Polka y Exposure", "Polka, Exposure, Bruised, Mourning y Sepulchre"], ["otros nueve", "otros cuatro"]],
    fr: [["Quinze", "Treize"], ["quinze", "treize"], ["Polka et Exposure", "Polka, Exposure, Bruised, Mourning et Sepulchre"], ["neuf autres", "quatre autres"]],
    de: [["Fünfzehn", "Dreizehn"], ["fünfzehn", "dreizehn"], ["Polka und Exposure", "Polka, Exposure, Bruised, Mourning und Sepulchre"], ["anderen neun", "anderen vier"]],
    cs: [["Patnáct", "Třináct"], ["patnáct", "třináct"], ["Polka a Exposure", "Polka, Exposure, Bruised, Mourning a Sepulchre"], ["zbylých devět si nese", "zbylé čtyři si nesou"]],
    tr: [["On beş", "On üç"], ["on beş", "on üç"], ["Polka ve Exposure", "Polka, Exposure, Bruised, Mourning ve Sepulchre"], ["diğer dokuzu", "diğer dördü"]],
    ja: [["十五", "十三"], ["Polka、Exposure", "Polka、Exposure、Bruised、Mourning、Sepulchre"], ["残る九つ", "残る四つ"]],
    pl: [["Piętnaście", "Trzynaście"], ["piętnaście", "trzynaście"], ["Polka i Exposure", "Polka, Exposure, Bruised, Mourning i Sepulchre"], ["pozostałe dziewięć niesie", "pozostałe cztery niosą"]],
    bn: [["পনেরোটি", "তেরোটি"], ["১৫টি", "১৩টি"], ["ছয়টিতে", "ন\u09DFটিতে"], ["Polka ও Exposure", "Polka, Exposure, Bruised, Mourning ও Sepulchre"], ["বাকি ন\u09DFটি", "বাকি চারটি"]],
    "zh-CN": [["十五", "十三"], ["Polka 和 Exposure", "Polka、Exposure、Bruised、Mourning 和 Sepulchre"], ["其余九套", "其余四套"]],
    "zh-TW": [["十五", "十三"], ["Polka 和 Exposure", "Polka、Exposure、Bruised、Mourning 和 Sepulchre"], ["其餘九套", "其餘四套"]],
    it: [["Quindici", "Tredici"], ["quindici", "tredici"], ["Polka ed Exposure", "Polka, Exposure, Bruised, Mourning e Sepulchre"], ["altri nove", "altri quattro"]],
    ru: [["Пятнадцать", "Тринадцать"], ["пятнадцать", "тринадцать"], ["Polka и Exposure", "Polka, Exposure, Bruised, Mourning и Sepulchre"], ["остальные девять", "остальные четыре"]],
    kk: [["Он бес", "Он үш"], ["он бес", "он үш"], ["Polka және Exposure", "Polka, Exposure, Bruised, Mourning және Sepulchre"], ["қалған тоғызы", "қалған төртеуі"]],
    uk: [["П'ятнадцять", "Тринадцять"], ["п'ятнадцять", "тринадцять"], ["Polka та Exposure", "Polka, Exposure, Bruised, Mourning та Sepulchre"], ["решта дев'ять", "решта чотири"]],
    nb: [["Femten", "Tretten"], ["femten", "tretten"], ["Polka og Exposure", "Polka, Exposure, Bruised, Mourning og Sepulchre"], ["de ni andre", "de fire andre"]],
    pt: [["Quinze", "Treze"], ["quinze", "treze"], ["Polka e Exposure", "Polka, Exposure, Bruised, Mourning e Sepulchre"], ["outros nove", "outros quatro"]],
    sl: [["Petnajst", "Trinajst"], ["petnajst", "trinajst"], ["Polka in Exposure", "Polka, Exposure, Bruised, Mourning in Sepulchre"], ["preostalih devet ima", "preostale štiri imajo"]],
    sv: [["Femton", "Tretton"], ["femton", "tretton"], ["Polka och Exposure", "Polka, Exposure, Bruised, Mourning och Sepulchre"], ["andra nio", "andra fyra"]],
    ko: [["Exposure은", "Exposure, Bruised, Mourning, Sepulchre은"], ["Exposure이", "Exposure, Bruised, Mourning, Sepulchre이"], ["나머지 아홉", "나머지 네"], ["블러드 테마", "Bruised 테마"], ["청색증 테마", "Bruised 테마"], ["탐욕 테마", "Bruised 테마"]],
    ar: [["الخمس عشرة", "الثلاث عشرة"], ["وExposure", "وExposure وBruised وMourning وSepulchre"], ["وللتسع الأخرى", "وللأربع الأخرى"], ["بسمة الدم", "بسمة Bruised"], ["بسمة الزرقة", "بسمة Bruised"], ["بسمة الجشع", "بسمة Bruised"]],
    fa: [["پانزده", "سیزده"], ["۱۵", "۱۳"], ["Polka و Exposure", "Polka، Exposure، Bruised، Mourning و Sepulchre"], ["نه طرح دیگر", "چهار طرح دیگر"]],
    he: [["חמש עשרה", "שלוש עשרה"], ["Polka ו-Exposure", "Polka, Exposure, Bruised, Mourning ו-Sepulchre"], ["תשע האחרות", "ארבע האחרות"], ["נושא דם", "נושא Bruised"], ["נושא כחלון", "נושא Bruised"], ["נושא חמדנות", "נושא Bruised"]],
    hi: [["पंद्रह", "तेरह"], ["Polka और Exposure", "Polka, Exposure, Bruised, Mourning और Sepulchre"], ["बाकी नौ", "बाकी चार"]],
    id: [["Lima belas", "Tiga belas"], ["lima belas", "tiga belas"], ["Polka, dan Exposure", "Polka, Exposure, Bruised, Mourning, dan Sepulchre"], ["sembilan lainnya", "empat lainnya"]],
    ur: [["پندرہ", "تیرہ"], ["Polka اور Exposure", "Polka، Exposure، Bruised، Mourning اور Sepulchre"], ["باقی نو", "باقی چار"], ["خون تھیم", "Bruised تھیم"], ["نیلگوں تھیم", "Bruised تھیم"], ["لالچ تھیم", "Bruised تھیم"]],
    nl: [["Vijftien", "Dertien"], ["vijftien", "dertien"], ["Polka en Exposure", "Polka, Exposure, Bruised, Mourning en Sepulchre"], ["andere negen", "andere vier"]],
    th: [["สิบห้า", "สิบสาม"], ["Polka และ Exposure", "Polka, Exposure, Bruised, Mourning และ Sepulchre"], ["อีกเก้าธีม", "อีกสี่ธีม"]]
  };
  Object.keys(I18N).forEach(function (locale) {
    if (linux[locale]) I18N[locale].kd_shot_21 = linux[locale];
    var count = words[locale] || [/28/g, "30"];
    ["f6h", "app_p3"].forEach(function (key) {
      if (I18N[locale][key]) I18N[locale][key] = I18N[locale][key].replace(count[0], count[1]);
    });
    if (!themes[locale]) return;
    ["f6h", "app_p3", "f6p", "tk_115", "and_look_d", "kd_shot_4", "kd_shot_7", "kd_shot_8", "kd_shot_11", "kd_shot_19"].forEach(function (key) {
      var text = I18N[locale][key];
      if (!text) return;
      themes[locale].forEach(function (change) { text = text.split(change[0]).join(change[1]); });
      I18N[locale][key] = text.replace(/\b57\b|57(?=[^\d])/g, "76").replace(/\b15\b|15(?=[^\d])/g, "13").replace(/\b(Blood|Greed|Cyanotic)\b/g, "Bruised");
    });
  });
}());
