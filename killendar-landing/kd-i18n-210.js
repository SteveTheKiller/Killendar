// Killendar 2.1.0 has 30 languages. This changes the number in the older translations, whose texts say 28.
// Load after the other kd-i18n files and before kd.js.
(function () {
  var words = {
    sv: [/tjugoåtta/g, "trettio"], sl: [/osemindvajset/g, "trideset"], vi: [/hai mươi tám/g, "ba mươi"], id: [/dua puluh delapan/g, "tiga puluh"],
    he: [/עשרים ושמונה/g, "שלושים"], fa: [/بیست و هشت/g, "سی"], ur: [/اٹھائیس/g, "تیس"], hi: [/अट्ठाईस/g, "तीस"], bn: [/২৮/g, "৩০"]
  };
  Object.keys(I18N).forEach(function (locale) {
    var count = words[locale] || [/28/g, "30"];
    ["f6h", "app_p3"].forEach(function (key) {
      if (I18N[locale][key]) I18N[locale][key] = I18N[locale][key].replace(count[0], count[1]);
    });
  });
}());
