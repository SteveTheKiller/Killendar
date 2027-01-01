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
  // Fifteen themes are thirteen, two more take accents, and the other nine are five. The themes have their English names here, and kd.js puts in the translated ones.
  var themes = {
    en: [["Fifteen", "Thirteen"], ["fifteen", "thirteen"], ["Polka and Exposure", "Polka, Exposure, Bruised and Sepulchre"], ["other nine", "other five"]],
    vi: [["Mười lăm", "Mười ba"], ["mười lăm", "mười ba"], ["Polka và Exposure", "Polka, Exposure, Bruised và Sepulchre"], ["chín giao diện", "năm giao diện"]],
    hu: [["Tizenöt", "Tizenhárom"], ["tizenöt", "tizenhárom"], ["Polka és az Exposure", "Polka, az Exposure, a Bruised és a Sepulchre"], ["másik kilenc", "másik öt"]],
    es: [["Quince", "Trece"], ["quince", "trece"], ["Polka y Exposure", "Polka, Exposure, Bruised y Sepulchre"], ["otros nueve", "otros cinco"]],
    fr: [["Quinze", "Treize"], ["quinze", "treize"], ["Polka et Exposure", "Polka, Exposure, Bruised et Sepulchre"], ["neuf autres", "cinq autres"]],
    de: [["Fünfzehn", "Dreizehn"], ["fünfzehn", "dreizehn"], ["Polka und Exposure", "Polka, Exposure, Bruised und Sepulchre"], ["anderen neun", "anderen fünf"]],
    cs: [["Patnáct", "Třináct"], ["patnáct", "třináct"], ["Polka a Exposure", "Polka, Exposure, Bruised a Sepulchre"], ["zbylých devět", "zbylých pět"]],
    tr: [["On beş", "On üç"], ["on beş", "on üç"], ["Polka ve Exposure", "Polka, Exposure, Bruised ve Sepulchre"], ["diğer dokuzu", "diğer beşi"]],
    ja: [["十五", "十三"], ["Polka、Exposure", "Polka、Exposure、Bruised、Sepulchre"], ["残る九つ", "残る五つ"]],
    pl: [["Piętnaście", "Trzynaście"], ["piętnaście", "trzynaście"], ["Polka i Exposure", "Polka, Exposure, Bruised i Sepulchre"], ["pozostałe dziewięć", "pozostałe pięć"]],
    bn: [["পনেরোটি", "তেরোটি"], ["১৫টি", "১৩টি"], ["ছয়টিতে", "আটটিতে"], ["Polka ও Exposure", "Polka, Exposure, Bruised ও Sepulchre"], ["বাকি ন\u09DFটি", "বাকি পাঁচটি"]],
    "zh-CN": [["十五", "十三"], ["Polka 和 Exposure", "Polka、Exposure、Bruised 和 Sepulchre"], ["其余九套", "其余五套"]],
    "zh-TW": [["十五", "十三"], ["Polka 和 Exposure", "Polka、Exposure、Bruised 和 Sepulchre"], ["其餘九套", "其餘五套"]],
    it: [["Quindici", "Tredici"], ["quindici", "tredici"], ["Polka ed Exposure", "Polka, Exposure, Bruised e Sepulchre"], ["altri nove", "altri cinque"]],
    ru: [["Пятнадцать", "Тринадцать"], ["пятнадцать", "тринадцать"], ["Polka и Exposure", "Polka, Exposure, Bruised и Sepulchre"], ["остальные девять", "остальные пять"]],
    kk: [["Он бес", "Он үш"], ["он бес", "он үш"], ["Polka және Exposure", "Polka, Exposure, Bruised және Sepulchre"], ["қалған тоғызы", "қалған бесеуі"]],
    uk: [["П'ятнадцять", "Тринадцять"], ["п'ятнадцять", "тринадцять"], ["Polka та Exposure", "Polka, Exposure, Bruised та Sepulchre"], ["решта дев'ять", "решта п'ять"]],
    nb: [["Femten", "Tretten"], ["femten", "tretten"], ["Polka og Exposure", "Polka, Exposure, Bruised og Sepulchre"], ["de ni andre", "de fem andre"]],
    pt: [["Quinze", "Treze"], ["quinze", "treze"], ["Polka e Exposure", "Polka, Exposure, Bruised e Sepulchre"], ["outros nove", "outros cinco"]],
    sl: [["Petnajst", "Trinajst"], ["petnajst", "trinajst"], ["Polka in Exposure", "Polka, Exposure, Bruised in Sepulchre"], ["preostalih devet", "preostalih pet"]],
    sv: [["Femton", "Tretton"], ["femton", "tretton"], ["Polka och Exposure", "Polka, Exposure, Bruised och Sepulchre"], ["andra nio", "andra fem"]],
    ko: [["Exposure은", "Exposure, Bruised, Sepulchre은"], ["Exposure이", "Exposure, Bruised, Sepulchre이"], ["나머지 아홉", "나머지 다섯"], ["블러드 테마", "Bruised 테마"], ["청색증 테마", "Bruised 테마"], ["탐욕 테마", "Bruised 테마"]],
    ar: [["الخمس عشرة", "الثلاث عشرة"], ["وExposure", "وExposure وBruised وSepulchre"], ["وللتسع الأخرى", "وللخمس الأخرى"], ["بسمة الدم", "بسمة Bruised"], ["بسمة الزرقة", "بسمة Bruised"], ["بسمة الجشع", "بسمة Bruised"]],
    fa: [["پانزده", "سیزده"], ["۱۵", "۱۳"], ["Polka و Exposure", "Polka، Exposure، Bruised و Sepulchre"], ["نه طرح دیگر", "پنج طرح دیگر"]],
    he: [["חמש עשרה", "שלוש עשרה"], ["Polka ו-Exposure", "Polka, Exposure, Bruised ו-Sepulchre"], ["תשע האחרות", "חמש האחרות"], ["נושא דם", "נושא Bruised"], ["נושא כחלון", "נושא Bruised"], ["נושא חמדנות", "נושא Bruised"]],
    hi: [["पंद्रह", "तेरह"], ["Polka और Exposure", "Polka, Exposure, Bruised और Sepulchre"], ["बाकी नौ", "बाकी पाँच"]],
    id: [["Lima belas", "Tiga belas"], ["lima belas", "tiga belas"], ["Polka, dan Exposure", "Polka, Exposure, Bruised, dan Sepulchre"], ["sembilan lainnya", "lima lainnya"]],
    ur: [["پندرہ", "تیرہ"], ["Polka اور Exposure", "Polka، Exposure، Bruised اور Sepulchre"], ["باقی نو", "باقی پانچ"], ["خون تھیم", "Bruised تھیم"], ["نیلگوں تھیم", "Bruised تھیم"], ["لالچ تھیم", "Bruised تھیم"]],
    nl: [["Vijftien", "Dertien"], ["vijftien", "dertien"], ["Polka en Exposure", "Polka, Exposure, Bruised en Sepulchre"], ["andere negen", "andere vijf"]],
    th: [["สิบห้า", "สิบสาม"], ["Polka และ Exposure", "Polka, Exposure, Bruised และ Sepulchre"], ["อีกเก้าธีม", "อีกห้าธีม"]]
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
      I18N[locale][key] = text.replace(/\b57\b|57(?=[^\d])/g, "69").replace(/\b15\b|15(?=[^\d])/g, "13").replace(/\b(Blood|Greed|Cyanotic)\b/g, "Bruised");
    });
  });
}());
