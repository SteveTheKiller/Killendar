// Killendar 2.1.0 has 30 languages and 11 themes. This changes the numbers in the older translations, whose texts say 28
// and 15, puts Bruised in place of Blood, Greed and Cyanotic, and Delirium in place of Ectoplasm and Malaise, and names the Linux
// picture in every language. Load after the other kd-i18n files and before kd.js.
(function () {
  var words = {
    sv: [/tjugoåtta/g, "trettio"], sl: [/osemindvajset/g, "trideset"], vi: [/hai mươi tám/g, "ba mươi"], id: [/dua puluh delapan/g, "tiga puluh"],
    he: [/עשרים ושמונה/g, "שלושים"], fa: [/بیست و هشت/g, "سی"], ur: [/اٹھائیس/g, "تیس"], hi: [/अट्ठाईस/g, "तीस"], bn: [/২৮/g, "৩০"]
  };
  // The Linux tab's picture.
  var linux = {
    vi: "Chế độ xem tháng trên Linux, giao diện Delirium", hu: "Havi nézet Linuxon, Delirium téma", es: "Vista mensual en Linux, tema Delirium",
    fr: "Vue mensuelle sous Linux, thème Delirium", de: "Monatsansicht unter Linux, Design Delirium", cs: "Měsíční zobrazení v Linuxu, motiv Delirium",
    tr: "Linux'ta ay görünümü, Delirium teması", ja: "Linux での月表示、Delirium テーマ", pl: "Widok miesiąca w systemie Linux, motyw Delirium",
    bn: "Linux-এ মাস ভিউ, Delirium থিম", "zh-CN": "Linux 上的月视图，Delirium 主题", "zh-TW": "Linux 上的月檢視，Delirium 主題",
    it: "Vista mensile su Linux, tema Delirium", ru: "Вид месяца в Linux, тема Delirium", kk: "Linux жүйесіндегі ай көрінісі, Delirium тақырыбы",
    uk: "Вигляд місяця в Linux, тема Delirium", nb: "Månedsvisning på Linux, Delirium-tema", pt: "Visualização mensal no Linux, tema Delirium",
    sl: "Mesečni pogled v Linuxu, tema Delirium", sv: "Månadsvy på Linux, temat Delirium", ko: "Linux의 월 보기, Delirium 테마",
    ar: "عرض الشهر على Linux بسمة Delirium", fa: "نمای ماه در Linux، طرح زمینه Delirium", he: "תצוגת חודש ב-Linux, ערכת נושא Delirium",
    hi: "Linux पर माह दृश्य, Delirium थीम", id: "Tampilan bulan di Linux, tema Delirium", ur: "Linux پر ماہانہ منظر، Delirium تھیم",
    nl: "Maandweergave op Linux, thema Delirium", th: "มุมมองเดือนบน Linux ธีม Delirium"
  };
  // Fifteen themes are eleven, four more take accents, and of the other nine only Decay is left. The themes have their English names here, and kd.js puts in the translated ones.
  var themes = {
    en: [["Fifteen", "Eleven"], ["fifteen", "eleven"], ["Polka and Exposure", "Polka, Exposure, Bruised, Mourning, Delirium and Sepulchre"], ["the other nine carry their own", "Decay carries its own"]],
    vi: [["Mười lăm", "Mười một"], ["mười lăm", "mười một"], ["Polka và Exposure", "Polka, Exposure, Bruised, Mourning, Delirium và Sepulchre"], ["chín giao diện còn lại", "Decay"]],
    hu: [["Tizenöt", "Tizenegy"], ["tizenöt", "tizenegy"], ["Polka és az Exposure", "Polka, az Exposure, a Bruised, a Mourning, a Delirium és a Sepulchre"], ["másik kilenc", "Decay"]],
    es: [["Quince", "Once"], ["quince", "once"], ["Polka y Exposure", "Polka, Exposure, Bruised, Mourning, Delirium y Sepulchre"], ["los otros nueve llevan", "Decay lleva"]],
    fr: [["Quinze", "Onze"], ["quinze", "onze"], ["Polka et Exposure", "Polka, Exposure, Bruised, Mourning, Delirium et Sepulchre"], ["les neuf autres portent la leur", "Decay porte la sienne"]],
    de: [["Fünfzehn", "Elf"], ["fünfzehn", "elf"], ["Polka und Exposure", "Polka, Exposure, Bruised, Mourning, Delirium und Sepulchre"], ["die anderen neun bringen ihre eigene mit", "Decay bringt seine eigene mit"]],
    cs: [["Patnáct", "Jedenáct"], ["patnáct", "jedenáct"], ["Polka a Exposure", "Polka, Exposure, Bruised, Mourning, Delirium a Sepulchre"], ["zbylých devět", "Decay"]],
    tr: [["On beş", "On bir"], ["on beş", "on bir"], ["Polka ve Exposure", "Polka, Exposure, Bruised, Mourning, Delirium ve Sepulchre"], ["diğer dokuzu", "Decay"]],
    ja: [["十五", "十一"], ["Polka、Exposure", "Polka、Exposure、Bruised、Mourning、Delirium、Sepulchre"], ["残る九つはそれぞれ", "Decay は"]],
    pl: [["Piętnaście", "Jedenaście"], ["piętnaście", "jedenaście"], ["Polka i Exposure", "Polka, Exposure, Bruised, Mourning, Delirium i Sepulchre"], ["pozostałe dziewięć", "Decay"]],
    bn: [["পনেরোটি", "এগারোটি"], ["১৫টি", "১১টি"], ["ছ\u09DFটিতে", "দশটিতে"], ["ছ\u09AF\u09BCটিতে", "দশটিতে"], ["Polka ও Exposure", "Polka, Exposure, Bruised, Mourning, Delirium ও Sepulchre"], ["বাকি ন\u09DFটি", "Decay"]],
    "zh-CN": [["十五", "十一"], ["Polka 和 Exposure", "Polka、Exposure、Bruised、Mourning、Delirium 和 Sepulchre"], ["其余九套各带", "Decay 带"]],
    "zh-TW": [["十五", "十一"], ["Polka 和 Exposure", "Polka、Exposure、Bruised、Mourning、Delirium 和 Sepulchre"], ["其餘九套各帶", "Decay 帶"]],
    it: [["i quindici", "gli undici"], ["Quindici", "Undici"], ["quindici", "undici"], ["Polka ed Exposure", "Polka, Exposure, Bruised, Mourning, Delirium e Sepulchre"], ["gli altri nove portano", "Decay porta"]],
    ru: [["Пятнадцать", "Одиннадцать"], ["пятнадцать", "одиннадцать"], ["Polka и Exposure", "Polka, Exposure, Bruised, Mourning, Delirium и Sepulchre"], ["остальные девять несут", "Decay несёт"], ["57 видов", "81 вид"]],
    kk: [["Он бес", "Он бір"], ["он бес", "он бір"], ["Polka және Exposure", "Polka, Exposure, Bruised, Mourning, Delirium және Sepulchre"], ["қалған тоғызы", "Decay"]],
    uk: [["П'ятнадцять", "Одинадцять"], ["п'ятнадцять", "одинадцять"], ["Polka та Exposure", "Polka, Exposure, Bruised, Mourning, Delirium та Sepulchre"], ["решта дев'ять несуть", "Decay несе"], ["57 виглядів", "81 вигляд"]],
    nb: [["Femten", "Elleve"], ["femten", "elleve"], ["Polka og Exposure", "Polka, Exposure, Bruised, Mourning, Delirium og Sepulchre"], ["de ni andre har sine egne", "Decay har sin egen"]],
    pt: [["Quinze", "Onze"], ["quinze", "onze"], ["Polka e Exposure", "Polka, Exposure, Bruised, Mourning, Delirium e Sepulchre"], ["os outros nove trazem os seus próprios", "Decay traz o seu próprio"]],
    sl: [["Petnajst", "Enajst"], ["petnajst", "enajst"], ["Polka in Exposure", "Polka, Exposure, Bruised, Mourning, Delirium in Sepulchre"], ["preostalih devet ima lastne barve", "Decay ima lastno barvo"]],
    sv: [["Femton", "Elva"], ["femton", "elva"], ["Polka och Exposure", "Polka, Exposure, Bruised, Mourning, Delirium och Sepulchre"], ["de andra nio har sina egna", "Decay har sin egen"]],
    ko: [["Exposure은", "Exposure, Bruised, Mourning, Delirium, Sepulchre은"], ["Exposure이", "Exposure, Bruised, Mourning, Delirium, Sepulchre이"], ["나머지 아홉 가지는 각자", "Decay는"], ["블러드 테마", "Bruised 테마"], ["청색증 테마", "Bruised 테마"], ["탐욕 테마", "Bruised 테마"]],
    ar: [["الخمس عشرة", "الإحدى عشرة"], ["وExposure", "وExposure وBruised وMourning وDelirium وSepulchre"], ["وللتسع الأخرى ألوانها الخاصة", "ولسمة Decay لونها الخاص"], ["بسمة الدم", "بسمة Bruised"], ["بسمة الزرقة", "بسمة Bruised"], ["بسمة الجشع", "بسمة Bruised"]],
    fa: [["پانزده", "یازده"], ["۱۵", "۱۱"], ["Polka و Exposure", "Polka، Exposure، Bruised، Mourning، Delirium و Sepulchre"], ["نه طرح دیگر رنگ خودشان را دارند", "Decay رنگ خودش را دارد"]],
    he: [["חמש עשרה", "אחת עשרה"], ["Polka ו-Exposure", "Polka, Exposure, Bruised, Mourning, Delirium ו-Sepulchre"], ["תשע האחרות נושאות את משלהן", "Decay נושאת את משלה"], ["נושא דם", "נושא Bruised"], ["נושא כחלון", "נושא Bruised"], ["נושא חמדנות", "נושא Bruised"]],
    hi: [["पंद्रह", "ग्यारह"], ["Polka और Exposure", "Polka, Exposure, Bruised, Mourning, Delirium और Sepulchre"], ["बाकी नौ के अपने रंग हैं", "Decay का अपना रंग है"]],
    id: [["Lima belas", "Sebelas"], ["lima belas", "sebelas"], ["Polka, dan Exposure", "Polka, Exposure, Bruised, Mourning, Delirium, dan Sepulchre"], ["sembilan lainnya", "Decay"]],
    ur: [["پندرہ", "گیارہ"], ["Polka اور Exposure", "Polka، Exposure، Bruised، Mourning، Delirium اور Sepulchre"], ["باقی نو کے اپنے اپنے رنگ ہیں", "Decay کا اپنا رنگ ہے"], ["خون تھیم", "Bruised تھیم"], ["نیلگوں تھیم", "Bruised تھیم"], ["لالچ تھیم", "Bruised تھیم"]],
    nl: [["Vijftien", "Elf"], ["vijftien", "elf"], ["Polka en Exposure", "Polka, Exposure, Bruised, Mourning, Delirium en Sepulchre"], ["De andere negen hebben hun eigen kleur", "Decay heeft zijn eigen kleur"]],
    th: [["สิบห้า", "สิบเอ็ด"], ["Polka และ Exposure", "Polka, Exposure, Bruised, Mourning, Delirium และ Sepulchre"], ["อีกเก้าธีม", "Decay "]]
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
      I18N[locale][key] = text.replace(/\b57\b|57(?=[^\d])/g, "81").replace(/\b15\b|15(?=[^\d])/g, "11").replace(/\b(Blood|Greed|Cyanotic)\b/g, "Bruised");
    });
    // Two pictures are of what was Malaise and Ectoplasm. Some languages have the translated name in these captions already.
    var names = I18N[locale].ui_theme_names;
    ["kd_shot_10", "kd_shot_15"].forEach(function (key) {
      var text = I18N[locale][key];
      if (!text) return;
      if (names) [names[4], names[6]].forEach(function (old) { text = text.split(old).join(names[8]); });
      I18N[locale][key] = text.replace(/\b(Ectoplasm|Malaise)\b/g, "Delirium");
    });
  });
}());
