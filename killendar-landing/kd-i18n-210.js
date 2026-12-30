// Killendar 2.1.0 has 30 languages. This changes the number in the older translations, whose texts say 28,
// and names the Linux picture in every language.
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
  Object.keys(I18N).forEach(function (locale) {
    if (linux[locale]) I18N[locale].kd_shot_21 = linux[locale];
    var count = words[locale] || [/28/g, "30"];
    ["f6h", "app_p3"].forEach(function (key) {
      if (I18N[locale][key]) I18N[locale][key] = I18N[locale][key].replace(count[0], count[1]);
    });
  });
}());
