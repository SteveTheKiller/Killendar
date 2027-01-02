/* killendar.net - theme swatches, accent flyout, screenshot strip, lightbox, version egg.
   No framework and no build step: the folder is dragged straight into Cloudflare Pages.
   Shared by index.html, technical.html and about.html.

   The theme list and the accent hexes are the app's own, from Themes/*.xaml. Accents exist
   only on the three neutral families (dark, light, black); every other theme carries its own
   built-in accent, so the flyout hides on those - the same rule the app's theme flyout
   follows. The six grunge palettes are ported from pdf-landing's kp.css. */
(function () {
  'use strict';

  // The highlighter ink of the Light theme, the same file on every site.
  document.head.appendChild(document.createElement('script')).src = new URL('landing-ink.js?v=3', document.currentScript.src).href;
  // The names of the top bar's icons, also the same file on every site.
  document.head.appendChild(document.createElement('script')).src = new URL('landing-bar.js?v=2', document.currentScript.src).href;
  // The themes in the order of their names in ui_theme_names.
  var NAMED = ['dark', 'light', 'black', 'bruised', 'ectoplasm', 'decay', 'malaise', 'sepulchre', 'delirium', 'mourning', 'trashpolka', 'exposure'];
  // Trash Polka, Exposure, Bruised, Mourning, Delirium and Sepulchre take an accent too, but each keeps its own, stored apart from the neutral families.
  var OWN = { trashpolka: { key: 'kcal-tp-accent', first: 'Red' }, exposure: { key: 'kcal-ex-accent', first: 'Orange' }, bruised: { key: 'kcal-br-accent', first: 'Red' }, mourning: { key: 'kcal-mo-accent', first: 'Purple' }, delirium: { key: 'kcal-de-accent', first: 'Red' }, sepulchre: { key: 'kcal-se-accent', first: 'Teal' } };
  // In these a color is the whole page's. landing-paper.css has them, by data-bruised, data-mourning, data-delirium and data-sepulchre.
  var WHOLE = ['bruised', 'mourning', 'delirium', 'sepulchre'];
  // Three colors of Bruised and two of Delirium were themes. A saved old name is read as its color, and stays saved until somebody picks something.
  var OLD = { blood: ['bruised', 'Red'], greed: ['bruised', 'Green'], cyanotic: ['bruised', 'Blue'], malaise: ['delirium', 'Teal'], ectoplasm: ['delirium', 'Purple'] };
  var THEMED = ['decay'];  // fixed-color wordmark art

  // Per-family accents. Each neutral defines its own red, and Dark's #DD504B is the one the
  // wordmark and the og-image are built on, which is why Red is the default.
  var ACCENTS = {
    dark:  { Red: '#FF7C77', Orange: '#E8962C', Yellow: '#EAD900', Green: '#22BB56', Teal: '#1FB8A8', Blue: '#50AEE8', Purple: '#C08FE6', Magenta: '#FF6CD1' },
    light: { Red: '#FF6F61', Orange: '#FF9F33', Yellow: '#FFE81A', Green: '#6BE45C', Teal: '#38DCCB', Blue: '#5CC4FF', Purple: '#BB80FF', Magenta: '#FF7AD0' },
    black: { Red: '#FF3131', Orange: '#FF910A', Yellow: '#FFEB00', Green: '#00FF66', Teal: '#0AFFE7', Blue: '#298DFF', Purple: '#C34AFF', Magenta: '#FF2BBD' },
    // Trash Polka: hover and pressed stay on the base color, like the app.
    trashpolka: { Red: '#D7263D', Orange: '#EE7B22', Yellow: '#EED500', Green: '#7A9A3A', Teal: '#1E9A96', Blue: '#3A6FD0', Purple: '#8A4CC2', Magenta: '#E4588E' },
    // Exposure: the bright tone is for what is thin, and what is filled is dark, except in yellow. Red and magenta are a little lighter than the app's #E64843 and #EB50A2, for small text.
    exposure: { Red: '#F06661', Orange: '#F26727', Yellow: '#EAD900', Green: '#46B855', Teal: '#39BDB8', Blue: '#50A2EB', Purple: '#B770E0', Magenta: '#F068B0' },
    // Bruised, Mourning, Delirium and Sepulchre: only the circles to pick from have these. Mourning's and Delirium's are their windows'
    // colors, and Delirium's second one comes from landing-paper.css.
    delirium: { Red: '#641D25', Orange: '#6E3A0C', Yellow: '#73510A', Green: '#0E4B31', Teal: '#563343', Blue: '#17326F', Purple: '#5E1764', Magenta: '#6E144C' },
    bruised: { Red: '#CC1A2B', Orange: '#E3701D', Yellow: '#EDD22E', Green: '#138A42', Teal: '#1A8888', Blue: '#1A7DB0', Purple: '#991FE8', Magenta: '#C63288' },
    mourning: { Red: '#D197A1', Orange: '#DBA682', Yellow: '#DBCD88', Green: '#9CB999', Teal: '#99CEC2', Blue: '#9EC5E1', Purple: '#AEA3C3', Magenta: '#C89EC3' },
    sepulchre: { Red: '#FEA9A5', Orange: '#FFAC76', Yellow: '#EFD55F', Green: '#97CD9C', Teal: '#8CCAC8', Blue: '#9BC2F6', Purple: '#CBB5F5', Magenta: '#F3A9D3' }
  };
  var DEFAULT_ACCENT = 'Red';

  var root = document.documentElement;
  var $ = function (id) { return document.getElementById(id); };
  var all = function (sel) { return Array.prototype.slice.call(document.querySelectorAll(sel)); };

  function store(k, v) { try { localStorage.setItem(k, v); } catch (e) {} }
  function read(k) { try { return localStorage.getItem(k); } catch (e) { return null; } }

  function theme() { return root.getAttribute('data-theme') || 'dark'; }
  function hasAccents(t) { return Object.prototype.hasOwnProperty.call(ACCENTS, t); }
  function accentKey(t) { return OWN[t] ? OWN[t].key : 'kcal-accent-name'; }
  function saved() { return OLD[read('kcal-theme')]; }   // the theme and the color an old name stands for
  function accentOf(t) { var was = saved(); return (was && was[0] === t && was[1]) || read(accentKey(t)) || (OWN[t] ? OWN[t].first : DEFAULT_ACCENT); }
  function accentName() { return accentOf(theme()); }

  function buildThemeFlyout() {
    var group = document.querySelector('.topbar .tgrp');
    if (!group || !group.parentNode) return;
    var toggle = document.createElement('button');
    toggle.type = 'button';
    toggle.className = 'theme-toggle';
    toggle.title = 'Theme';
    toggle.setAttribute('aria-label', 'Choose theme');
    toggle.setAttribute('aria-haspopup', 'true');
    toggle.setAttribute('aria-expanded', 'false');
    var preview = document.createElement('span');
    preview.setAttribute('aria-hidden', 'true');
    toggle.appendChild(preview);
    group.parentNode.insertBefore(toggle, group);
    function closeFlyout(focusToggle) {
      group.classList.remove('open');
      toggle.setAttribute('aria-expanded', 'false');
      if (focusToggle) toggle.focus();
    }
    function syncPreview(name) {
      var active = group.querySelector('.swatch[data-theme="' + name + '"]') || group.querySelector('.swatch');
      if (active) { preview.className = active.className; preview.style.cssText = active.style.cssText; }   // the accent stands in the style
      preview.removeAttribute('aria-pressed');
    }
    toggle.addEventListener('click', function (e) {
      e.stopPropagation();
      var opening = !group.classList.contains('open');
      group.classList.toggle('open', opening);
      toggle.setAttribute('aria-expanded', opening ? 'true' : 'false');
    });
    group.addEventListener('click', function (e) {
      var swatch = e.target.closest('.swatch[data-theme]');
      if (!swatch) return;
      syncPreview(swatch.getAttribute('data-theme'));
      closeFlyout(false);
    });
    document.addEventListener('click', function (e) {
      if (!group.contains(e.target) && !toggle.contains(e.target)) closeFlyout(false);
    });
    document.addEventListener('keydown', function (e) {
      if (e.key === 'Escape' && group.classList.contains('open')) closeFlyout(true);
    });
    syncPreview(theme());
  }
  buildThemeFlyout();

  // ---- Accent ----

  // Text on an accent fill uses white or near-black, whichever contrasts more with that fill.
  // Three accents are drawn lighter as text, for contrast. Swatches and filled buttons use the app's own color.
  var FILL = { '#FF7C77': '#EA524C', '#FF3131': '#FF2929', '#C34AFF': '#BD37FF',
    '#F06661': '#57070A', '#F26727': '#662108', '#46B855': '#0B381A', '#39BDB8': '#053C40', '#50A2EB': '#082852', '#B770E0': '#3C154C', '#F068B0': '#540A2D' };
  // Exposure's yellow is Dark's too, and only Exposure fills with a darker one.
  function fillOf(hex) { return hex === '#EAD900' && root.getAttribute('data-theme') === 'exposure' ? '#B09F00' : FILL[String(hex).toUpperCase()] || hex; }
  function readableOn(hex) {
    var lum = function (h) { var c = [1, 3, 5].map(function (i) { var v = parseInt(h.substr(i, 2), 16) / 255; return v <= 0.03928 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4); }); return 0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2]; };
    var l = lum(hex), dark = lum('#1e1f22');
    return (1.05 / (l + 0.05)) >= ((l + 0.05) / (dark + 0.05)) ? '#ffffff' : '#1e1f22';
  }

  function applyAccent(name) {
    var t = theme(), sw = $('accentSwitch');
    // Also while another theme is on, for the pieces in the theme menu.
    WHOLE.forEach(function (w) { root.setAttribute('data-' + w, (t === w ? name : accentOf(w)).toLowerCase()); });
    root.toggleAttribute('data-yellow-outline', t === 'light' && hasAccents(t));
    ['dark', 'light', 'black', 'trashpolka', 'exposure'].forEach(function (neutralTheme) {
      if (accentKey(neutralTheme) !== accentKey(t)) return;
      var preview = ACCENTS[neutralTheme][name] || ACCENTS[neutralTheme][DEFAULT_ACCENT];
      document.querySelectorAll('.sw-' + neutralTheme).forEach(function (dot) {
        dot.style.setProperty('--sw-accent', fillOf(preview));
      });
    });
    if (!hasAccents(t) || WHOLE.indexOf(t) >= 0) {
      root.style.removeProperty('--accent');
      root.style.removeProperty('--btn');
      root.style.removeProperty('--btn-text');
      root.style.removeProperty('--accent-text');
      if (sw) sw.hidden = !hasAccents(t);    // .accent-switch[hidden] keeps the layout slot, so nothing shifts
      if (window.TrashPolka) window.TrashPolka.clear();
      if (window.Exposure) window.Exposure.clear();
      paintAccents();
      updateLogos();
      return;
    }
    if (sw) sw.hidden = false;
    var hex = ACCENTS[t][name] || ACCENTS[t][DEFAULT_ACCENT];
    root.style.setProperty('--accent', hex);
    if (fillOf(hex) !== hex) root.style.setProperty('--btn', fillOf(hex)); else root.style.removeProperty('--btn');
    root.style.setProperty('--btn-text', readableOn(fillOf(hex)));
    root.style.setProperty('--accent-text', readableOn(hex));
    store('kcal-accent', hex);
    store(accentKey(t), name);
    if (window.TrashPolka) { if (t === 'trashpolka') window.TrashPolka.apply(hex); else window.TrashPolka.clear(); }
    if (window.Exposure) { if (t === 'exposure') window.Exposure.apply(hex); else window.Exposure.clear(); }
    paintAccents();
    updateLogos();
  }

  // ---- Wordmark ----

  // The wordmark is an SVG with the accent baked in, so it is swapped rather than recolored.
  // Files come from Killer Branding/make-logo-svgs.py and mirror the app's live wordmark color.
  function updateLogos() {
    var t = theme();
    var src;
    if (THEMED.indexOf(t) >= 0) {
      // Fixed-color themes carry their own wordmark art, colored with the theme's in-app
      // PrimaryBrush (make-logo-svgs.py --themes).
      src = 'brand/killendar-whole-' + t + '.svg';
    } else {
      // Three variants, not two. Black is its own family with its own six hexes (its red is
      // #FF2929, not dark's #DD504B), so using the dark art there would put a wordmark on the
      // page whose accent disagreed with every other accent on it.
      // Trash Polka has no wordmark art of its own yet, so it uses the Black one in its accent. Exposure's has light letters.
      var variant = (t === 'light' || t === 'exposure' || WHOLE.indexOf(t) >= 0) ? t :(t === 'black' || t === 'trashpolka') ? 'black' : 'dark';
      var color = hasAccents(t) ? accentName().toLowerCase() : DEFAULT_ACCENT.toLowerCase();
      src = 'brand/killendar-whole-' + variant + '-' + color + '.svg';
    }
    // The icon and the name in one piece. Only a place without the icon (wm-words) has the name alone.
    all('img.wm-logo').forEach(function (img) { img.src = img.classList.contains('wm-words') ? src.replace('-whole-', '-logo-') : src; });
  }

  function paintAccents() {
    var t = theme();
    if (!hasAccents(t)) return;
    var active = accentName(), tog = $('accentToggle');
    if (tog) tog.style.background = fillOf(ACCENTS[t][active] || ACCENTS[t][DEFAULT_ACCENT]);
    all('.acc').forEach(function (b) {
      var hex = ACCENTS[t][b.getAttribute('data-accent')];
      if (!hex) return;
      // color as well as background: the pressed ring is drawn with currentColor.
      b.style.background = fillOf(hex);
      b.style.color = fillOf(hex);
      b.setAttribute('aria-pressed', b.getAttribute('data-accent') === active ? 'true' : 'false');
    });
  }

  // ---- Theme ----

  function applyTheme(id) {
    root.setAttribute('data-theme', id);
    // Re-resolve the accent: the same name is a different hex in each family, and some themes have none at all.
    applyAccent(accentName());
    all('.swatch[data-theme]').forEach(function (b) {
      b.setAttribute('aria-pressed', b.getAttribute('data-theme') === id ? 'true' : 'false');
    });
  }

  // Saves what somebody picks. An old theme's color becomes Bruised's or Delirium's own first, so that it's there when they come back to it.
  function pickTheme(id) {
    var was = saved();
    if (was) store(accentKey(was[0]), was[1]);
    store('kcal-theme', id);
    applyTheme(id);
  }
  function pickAccent(name) {
    var t = theme();
    store(accentKey(t), name);
    if (saved()) store('kcal-theme', t);
    applyAccent(name);
  }

  // ---- Screenshot strip: populate the sidebar thumbnails, then fade the top/bottom edge
  // while there is more to scroll (KillerPDF's pdf-landing pattern) ----

  // One line per screenshot, describing what it actually shows - the tooltip on hover.
  // The front page's hero fade and feature tabs name a shot by its number in data-idx.
  var SHOTS;
  function wireScreenshots() {
    SHOTS = [
      { src: 'screenshots/01.png', desc: 'Month view, Dark theme with the red accent - holidays named on their day, and a Family calendar shown beside the open one' },
      { src: 'screenshots/02.png', desc: 'Week view, Decay theme - Tokyo hours beside your own, and Thanksgiving named in the day header' },
      { src: 'screenshots/03.png', desc: 'Day view, 98SE theme - a monthly repeat on the second Tuesday that moves to the next workday, plus one extra date' },
      { src: 'screenshots/04.png', desc: 'Agenda view, Bruised theme - the days ahead as a list, labels under the toolbar icons' },
      { src: 'screenshots/05.png', desc: 'Month view, Light theme - the day panel docked on the right' },
      { src: 'screenshots/06.png', desc: 'Reminders, Mourning theme - snooze or dismiss each one as it comes due' },
      { src: 'screenshots/07.png', desc: 'Search, Bruised theme with the blue accent - every appointment that matches a word, past and upcoming' },
      { src: 'screenshots/08.png', desc: 'Recently deleted, Bruised theme with the green accent - anything deleted in the last 30 days, one click to restore it' },
      { src: 'screenshots/09.png', desc: 'Killendars, Sepulchre theme - every calendar file in the folder, with its last automatic backup' },
      { src: 'screenshots/10.png', desc: 'Date settings, Delirium theme - work days and hours, the holiday calendar and a second time zone' },
      { src: 'screenshots/11.png', desc: 'Themes, Exposure theme with the teal accent - eleven themes, accents and Film Grain' },
      { src: 'screenshots/12.png', desc: 'A printed month - appointments in their category colors, with the color key at the top' },
      { src: 'screenshots/13.png', desc: 'Year view, Trash Polka theme - the busier the day, the deeper its color' },
      { src: 'screenshots/14.png', desc: 'App Settings, Delirium theme - startup, tray and menu choices in one window' },
      { src: 'screenshots/15.png', desc: 'An appointment\'s right-click card, Delirium theme - every action is a tile, with its shortcut where it has one' },
      { src: 'screenshots/16.png', desc: 'Week view in Arabic, Trash Polka theme with the blue accent - the whole window reads right to left' },
      { src: 'screenshots/android-1.jpg', desc: 'Month view on the phone, Black theme with the blue accent - the day\'s appointments filled with their category colors' },
      { src: 'screenshots/android-2.jpg', desc: 'The sidebar on the phone, Trash Polka theme - every view, plus import, export, categories, language, theme and settings' },
      { src: 'screenshots/android-3.jpg', desc: 'Editing an appointment on the phone, Bruised theme with the blue accent - date, time, place and categories' },
      { src: 'screenshots/sync.webp', desc: 'The same calendar on the computer and on three phones - month, agenda and sync' },
      { src: 'screenshots/linux.webp', desc: 'Month view on Linux, Delirium theme' }
    ];
    all('.shotfade img[data-idx], .fx-shot img[data-idx]').forEach(function (img) {
      var shot = SHOTS[+img.getAttribute('data-idx') - 1];
      if (!shot) return;
      img.setAttribute('data-en-desc', shot.desc);
      img.alt = shot.desc; img.title = shot.desc;
    });
    var strip = $('sbThumbs');
    if (!strip) return;
    var placeholder = strip.querySelector('.sb-empty');
    if (placeholder) placeholder.remove();
    SHOTS.forEach(function (shot, idx) {
      var b = document.createElement('button');
      b.className = 'sb-thumb';
      b.title = shot.desc;
      b.setAttribute('aria-label', shot.desc);
      var img = document.createElement('img');
      img.src = shot.src;
      img.alt = shot.desc;
      img.title = shot.desc;
      img.loading = 'lazy';
      // Fires after wireStrip() is wired below - nudge its scroll/resize listener to
      // recompute once each image has its real height, since the strip's scrollHeight
      // isn't accurate until then.
      img.addEventListener('load', function () { window.dispatchEvent(new Event('resize')); });
      img.addEventListener('error', function () { window.dispatchEvent(new Event('resize')); });
      b.appendChild(img);
      strip.appendChild(b);
    });
  }

  function wireStrip() {
    var strip = $('sbThumbs');
    if (!strip) return;
    var top = document.querySelector('.sb-fade-top'),
        bot = document.querySelector('.sb-fade-bottom');
    function update() {
      if (!top || !bot) return;
      var more = strip.scrollHeight - strip.clientHeight - strip.scrollTop;
      top.classList.toggle('on', strip.scrollTop > 4);
      bot.classList.toggle('on', more > 4);
    }
    strip.addEventListener('scroll', update);
    window.addEventListener('resize', update);
    update();
  }

  // ---- Lightbox ----

  function wireLightbox() {
    var box = $('lightbox'), img = $('lightboxImg');
    var caption = $('lightboxCaption');
    var lastTrigger = null;
    if (!box || !img) return;
    document.addEventListener('click', function (e) {
      var t = e.target;
      if (!t.closest) return;
      var frame = t.closest('.shotfade, .fx-shot');
      if (frame) {
        // The hero fade shows one shot at a time: open the one on screen.
        t = frame.querySelector('img.on') || frame.querySelector('img');
      } else if (t.tagName !== 'IMG' || !t.closest('#sbThumbs')) {
        return;
      }
      if (!t) return;
      var description = t.alt || 'Killendar screenshot';
      lastTrigger = t.closest('button');
      img.src = t.getAttribute('data-full') || t.src;
      img.alt = description;
      img.title = description;
      if (caption) caption.textContent = description;
      box.setAttribute('aria-hidden', 'false');
      box.classList.add('show');
      setBackgroundInert(true);
      box.focus();
    });
    // aria-modal only describes a modal; it does not make one. While the screenshot is open,
    // everything else on the page is inert (no focus, no clicks, hidden from screen readers),
    // and Tab stays on the dialog, which has nothing else to move to.
    function setBackgroundInert(on) {
      Array.prototype.forEach.call(document.body.children, function (el) {
        if (el === box || el.tagName === 'SCRIPT') return;
        if (on) el.setAttribute('inert', '');
        else el.removeAttribute('inert');
      });
    }
    function closeBox() {
      if (!box.classList.contains('show')) return;
      box.classList.remove('show');
      box.setAttribute('aria-hidden', 'true');
      setBackgroundInert(false);
      if (lastTrigger) lastTrigger.focus();
    }
    box.addEventListener('click', closeBox);
    document.addEventListener('keydown', function (e) {
      if (!box.classList.contains('show')) return;
      if (e.key === 'Escape') {
        closeBox();
        e.preventDefault();
      } else if (e.key === 'Tab') {
        box.focus();
        e.preventDefault();
      }
    });
  }

  // ---- Scroll-spy outline nav (technical, about) - KillerPDF's pdf-landing pattern verbatim.
  // Highlights the sidebar link for whichever section is currently in view. ----
  // A page that groups its outline into collapsible sections publishes window.knOutlineReveal
  // before this file loads; the call is guarded, so a page without one is unaffected.

  function wireOutline() {
    var links = all('.outline a');
    if (!links.length) return;
    var secs = links.map(function (a) { return document.querySelector(a.getAttribute('href')); }).filter(Boolean);
    var sc = document.querySelector('.content-scroll');
    function onScroll() {
      var y = (sc ? sc.scrollTop : window.scrollY) + 100, cur = secs[0], active = null;
      secs.forEach(function (s) { if (s && s.offsetTop <= y) cur = s; });
      links.forEach(function (a) {
        var on = !!cur && a.getAttribute('href') === '#' + cur.id;
        a.classList.toggle('on', on);
        if (on) active = a;
      });
      if (active && window.knOutlineReveal) window.knOutlineReveal(active);
    }
    (sc || window).addEventListener('scroll', onScroll, { passive: true });
    onScroll();
  }

  // ---- Easter egg: click the version number. The family one - it rains, then it quips. ----

  function wireEgg() {
    var egg = $('verEgg'), toast = $('eggToast');
    if (!egg) return;
    egg.addEventListener('click', function () {
      for (var i = 0; i < 18; i++) {
        var d = document.createElement('span');
        d.className = 'drip';
        d.style.left = (Math.random() * 100) + 'vw';
        d.style.height = (18 + Math.random() * 64) + 'px';
        d.style.opacity = (0.6 + Math.random() * 0.4).toFixed(2);
        var dur = 1.1 + Math.random() * 1.6;
        d.style.animation = 'dripfall ' + dur + 's linear forwards';
        d.style.animationDelay = (Math.random() * 0.5) + 's';
        document.body.appendChild(d);
        (function (el) { setTimeout(function () { el.remove(); }, (dur + 0.8) * 1000); })(d);
      }
      if (toast) {
        toast.textContent = eggText();
        toast.classList.add('show');
        clearTimeout(egg._t);
        egg._t = setTimeout(function () { toast.classList.remove('show'); }, 2800);
      }
    });
  }

  // ---- Language (the page speaks the app's languages) ----
  // The dictionary itself lives in kd-i18n.js, which every page loads BEFORE this file.
  // English is not really in that table: it IS the page, snapshotted off the DOM at boot, so the
  // markup stays the single source of truth for en and switching back restores it exactly.
  // kd-i18n.js still carries a full en block as the reference for translators, and it covers
  // keys belonging to the other pages.
  // The hero-info card carries no data-i18n on purpose - release.ps1 rewrites it by matching
  // the literal English label spans. Values may contain markup; they are our own strings.

  var LANGS = ['en', 'es', 'fr', 'de', 'cs', 'tr', 'vi', 'ja', 'pl', 'bn', 'zh-CN', 'zh-TW', 'hu', 'it', 'ru', 'uk', 'nb', 'pt', 'kk', 'sl', 'sv', 'ko', 'ar', 'he', 'fa', 'ur', 'hi', 'id', 'nl', 'th'];
  // These four read right to left: applyLang sets dir="rtl" on <html> and the page mirrors.
  var RTL = { ar: 1, he: 1, fa: 1, ur: 1 };

  // Flag SVGs, KillerPDF's kp.js set verbatim; the toggle wears the chosen language's flag.
  var FLAGS = {
    sl: '<svg viewBox="0 0 24 24"><rect width="24" height="8" fill="#fff"/><rect y="8" width="24" height="8" fill="#005da4"/><rect y="16" width="24" height="8" fill="#ed1c24"/><path d="M4 4h7v6c0 3-3.5 5-3.5 5S4 13 4 10Z" fill="#005da4" stroke="#ed1c24" stroke-width=".5"/><path d="m5 10 1.5-2 1 1 1-1 1.5 2v1H5Z" fill="#fff"/></svg>',
    en: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#fff"/><g fill="#b22234"><rect width="24" height="1.85"/><rect y="3.7" width="24" height="1.85"/><rect y="7.4" width="24" height="1.85"/><rect y="11.1" width="24" height="1.85"/><rect y="14.8" width="24" height="1.85"/><rect y="18.5" width="24" height="1.85"/><rect y="22.2" width="24" height="1.8"/></g><rect width="11" height="12.95" fill="#3c3b6e"/></svg>',
    es: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#c60b1e"/><rect y="6" width="24" height="12" fill="#ffc400"/></svg>',
    de: '<svg viewBox="0 0 24 24"><rect width="24" height="8" fill="#000"/><rect y="8" width="24" height="8" fill="#dd0000"/><rect y="16" width="24" height="8" fill="#ffce00"/></svg>',
    fr: '<svg viewBox="0 0 24 24"><rect width="8" height="24" fill="#0055a4"/><rect x="8" width="8" height="24" fill="#fff"/><rect x="16" width="8" height="24" fill="#ef4135"/></svg>',
    ja: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#fff"/><circle cx="12" cy="12" r="7" fill="#bc002d"/></svg>',
    tr: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#e30a17"/><circle cx="9.5" cy="12" r="5" fill="#fff"/><circle cx="11" cy="12" r="4" fill="#e30a17"/><polygon points="15.5,9.4 16.12,11.15 17.97,11.2 16.5,12.32 17.03,14.1 15.5,13.05 13.97,14.1 14.5,12.32 13.03,11.2 14.88,11.15" fill="#fff"/></svg>',
    vi: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#da251d"/><polygon points="12,4.5 13.76,9.93 19.47,9.93 14.86,13.28 16.62,18.72 12,15.36 7.38,18.72 9.14,13.28 4.53,9.93 10.24,9.93" fill="#ff0"/></svg>',
    'zh-TW': '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#fe0000"/><rect width="12" height="12" fill="#000095"/><polygon points="6,3 7.2,6.6 11,6.6 7.9,8.8 9.1,12.4 6,10.2 2.9,12.4 4.1,8.8 1,6.6 4.8,6.6" fill="#fff"/></svg>',
    'zh-CN': '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#de2910"/><polygon points="4,3 4.9,5.6 7.6,5.6 5.4,7.3 6.2,9.9 4,8.3 1.8,9.9 2.6,7.3 0.4,5.6 3.1,5.6" fill="#ffde00"/></svg>',
    bn: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#006a4e"/><circle cx="10.5" cy="12" r="6" fill="#f42a41"/></svg>',
    cs: '<svg viewBox="0 0 24 24"><rect width="24" height="12" fill="#fff"/><rect y="12" width="24" height="12" fill="#d7141a"/><polygon points="0,0 12,12 0,24" fill="#11457e"/></svg>',
    pl: '<svg viewBox="0 0 24 24"><rect width="24" height="12" fill="#fff"/><rect y="12" width="24" height="12" fill="#dc143c"/></svg>',
    hu: '<svg viewBox="0 0 24 24"><rect width="24" height="8" fill="#ce2939"/><rect y="8" width="24" height="8" fill="#fff"/><rect y="16" width="24" height="8" fill="#477050"/></svg>',
    it: '<svg viewBox="0 0 24 24"><rect width="8" height="24" fill="#009246"/><rect x="8" width="8" height="24" fill="#fff"/><rect x="16" width="8" height="24" fill="#ce2b37"/></svg>',
    ru: '<svg viewBox="0 0 24 24"><rect width="24" height="8" fill="#fff"/><rect y="8" width="24" height="8" fill="#0039a6"/><rect y="16" width="24" height="8" fill="#d52b1e"/></svg>',
    uk: '<svg viewBox="0 0 24 24"><rect width="24" height="12" fill="#0057b7"/><rect y="12" width="24" height="12" fill="#ffd700"/></svg>',
    nb: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#ba0c2f"/><rect x="6" width="6" height="24" fill="#fff"/><rect y="9" width="24" height="6" fill="#fff"/><rect x="7.5" width="3" height="24" fill="#00205b"/><rect y="10.5" width="24" height="3" fill="#00205b"/></svg>',
    pt: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#009c3b"/><polygon points="12,3.5 21.5,12 12,20.5 2.5,12" fill="#ffdf00"/><circle cx="12" cy="12" r="4.6" fill="#002776"/></svg>',
    // Sun over a soaring steppe eagle: four crossed bars make the rays, the disc covers their
    // middle, and the bird is one polygon - the same trick the tr star uses.
    kk: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#00afca"/><circle cx="12" cy="12" r="4.5" fill="#f6d34a"/><g stroke="#f6d34a" stroke-width="1"><path d="M12 3v3M12 18v3M3 12h3M18 12h3M5.6 5.6l2.1 2.1M16.3 16.3l2.1 2.1M18.4 5.6l-2.1 2.1M7.7 16.3l-2.1 2.1"/></g></svg>',
    sv: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#006aa7"/><rect x="7" width="4" height="24" fill="#fecc00"/><rect y="10" width="24" height="4" fill="#fecc00"/></svg>',
    // Taegeuk in the middle, a trigram in each corner; solid bars are one rect, broken bars two.
    ko: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#fff"/><g transform="rotate(34 12 12)"><circle cx="12" cy="12" r="5.2" fill="#0047a0"/><path d="M6.8 12a5.2 5.2 0 0 1 10.4 0a2.6 2.6 0 0 0-5.2 0a2.6 2.6 0 0 1-5.2 0Z" fill="#cd2e3a"/></g><g fill="#000"><g transform="translate(4.3 4.3) rotate(-45)"><rect x="-1.8" y="-1.75" width="3.6" height=".7"/><rect x="-1.8" y="-.35" width="3.6" height=".7"/><rect x="-1.8" y="1.05" width="3.6" height=".7"/></g><g transform="translate(4.3 19.7) rotate(45)"><rect x="-1.8" y="-1.75" width="3.6" height=".7"/><rect x="-1.8" y="-.35" width="1.5" height=".7"/><rect x=".3" y="-.35" width="1.5" height=".7"/><rect x="-1.8" y="1.05" width="3.6" height=".7"/></g><g transform="translate(19.7 4.3) rotate(45)"><rect x="-1.8" y="-1.75" width="1.5" height=".7"/><rect x=".3" y="-1.75" width="1.5" height=".7"/><rect x="-1.8" y="-.35" width="3.6" height=".7"/><rect x="-1.8" y="1.05" width="1.5" height=".7"/><rect x=".3" y="1.05" width="1.5" height=".7"/></g><g transform="translate(19.7 19.7) rotate(-45)"><rect x="-1.8" y="-1.75" width="1.5" height=".7"/><rect x=".3" y="-1.75" width="1.5" height=".7"/><rect x="-1.8" y="-.35" width="1.5" height=".7"/><rect x=".3" y="-.35" width="1.5" height=".7"/><rect x="-1.8" y="1.05" width="1.5" height=".7"/><rect x=".3" y="1.05" width="1.5" height=".7"/></g></g></svg>',
    // The app's own flags (Controls/LanguageFlags.cs), drawn the same way here. Arabic is the
    // language of more than twenty countries, so it gets no one country's flag: its letter ain on green.
    ar: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#007a3d"/><text x="12" y="12.5" text-anchor="middle" dominant-baseline="central" font-family="Segoe UI, Tahoma, sans-serif" font-size="16" fill="#fff">ع</text></svg>',
    he: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#fff"/><rect y="3.5" width="24" height="3" fill="#0038b8"/><rect y="17.5" width="24" height="3" fill="#0038b8"/><path d="M12 8.2 15.3 13.9 8.7 13.9Z M12 15.8 8.7 10.1 15.3 10.1Z" fill="none" stroke="#0038b8" stroke-width="1"/></svg>',
    fa: '<svg viewBox="0 0 24 24"><rect width="24" height="8" fill="#239f40"/><rect y="8" width="24" height="8" fill="#fff"/><rect y="16" width="24" height="8" fill="#da0000"/><path d="M12 9.2v5.6M10.4 9.8a2.4 2.4 0 0 0 0 4.4M13.6 9.8a2.4 2.4 0 0 1 0 4.4" fill="none" stroke="#da0000" stroke-width=".9"/></svg>',
    ur: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#01411c"/><rect width="6" height="24" fill="#fff"/><circle cx="14.6" cy="12.4" r="5" fill="#fff"/><circle cx="16" cy="11.2" r="4.3" fill="#01411c"/><polygon points="18,7.9 18.38,8.97 19.52,9.01 18.62,9.7 18.94,10.79 18,10.15 17.06,10.79 17.38,9.7 16.48,9.01 17.62,8.97" fill="#fff"/></svg>',
    hi: '<svg viewBox="0 0 24 24"><rect width="24" height="8" fill="#ff9933"/><rect y="8" width="24" height="8" fill="#fff"/><rect y="16" width="24" height="8" fill="#138808"/><circle cx="12" cy="12" r="2.8" fill="none" stroke="#000080" stroke-width=".7"/><path d="M12 9.2v5.6M9.2 12h5.6M10 10l4 4M14 10l-4 4" stroke="#000080" stroke-width=".4"/></svg>',
    id: '<svg viewBox="0 0 24 24"><rect width="24" height="12" fill="#ce1126"/><rect y="12" width="24" height="12" fill="#fff"/></svg>',
    nl: '<svg viewBox="0 0 24 24"><rect width="24" height="8" fill="#ae1c28"/><rect y="8" width="24" height="8" fill="#fff"/><rect y="16" width="24" height="8" fill="#21468b"/></svg>',
    th: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#a51931"/><rect y="4" width="24" height="16" fill="#f4f5f8"/><rect y="8" width="24" height="8" fill="#2d2a4a"/></svg>'
  };

  // Each menu row leads with the same round flag the toggle shows and ends with the locale
  // tag, matching killertools.net. Keys are lowercase: zh is Traditional, zh-cn Simplified.
  var LANG_CODES = { en: 'en-US', bn: 'bn-BD', cs: 'cs-CZ', de: 'de-DE', es: 'es-ES', fr: 'fr-FR', hu: 'hu-HU', it: 'it-IT', ja: 'ja-JP', kk: 'kk-KZ', ko: 'ko-KR', nb: 'nb-NO', pl: 'pl-PL', pt: 'pt-BR', ru: 'ru-RU', sl: 'sl-SI', sv: 'sv-SE', tr: 'tr-TR', uk: 'uk-UA', vi: 'vi-VN', zh: 'zh-TW', 'zh-tw': 'zh-TW', 'zh-cn': 'zh-CN', ar: 'ar', he: 'he-IL', fa: 'fa-IR', ur: 'ur-PK', hi: 'hi-IN', id: 'id-ID', nl: 'nl-NL', th: 'th-TH' };
  [].forEach.call(document.querySelectorAll('.lang-item[data-lang]'), function (b) {
    var f = FLAGS[b.getAttribute('data-lang')];
    if (f && !b.querySelector('.lang-flag')) b.insertAdjacentHTML('afterbegin', '<span class="lang-flag" aria-hidden="true">' + f + '</span>');
    var c = LANG_CODES[String(b.getAttribute('data-lang')).toLowerCase()];
    if (c && !b.querySelector('.lang-code')) b.insertAdjacentHTML('beforeend', '<span class="lang-code">' + c + '</span>');
  });
  // The language menu matches killertools.net row for row: the same native names in the
  // same order (English first, then by locale code). The one in use is a selected piece.
  var LANG_NAMES = { en: 'English', bn: 'বাংলা', cs: 'Čeština', de: 'Deutsch', es: 'Español', fr: 'Français', hu: 'Magyar', it: 'Italiano', ja: '日本語', kk: 'Қазақша', ko: '한국어', nb: 'Norsk', pl: 'Polski', pt: 'Português', ru: 'Русский', sl: 'Slovenščina', sv: 'Svenska', tr: 'Türkçe', uk: 'Українська', vi: 'Tiếng Việt', 'zh-cn': '简体中文', zh: '繁體中文', 'zh-tw': '繁體中文', ar: 'العربية', he: 'עברית', fa: 'فارسی', ur: 'اردو', hi: 'हिन्दी', id: 'Bahasa Indonesia', nl: 'Nederlands', th: 'ไทย' };
  var LANG_ORDER = ['en', 'ar', 'bn', 'cs', 'de', 'es', 'fa', 'fr', 'he', 'hi', 'hu', 'id', 'it', 'ja', 'kk', 'ko', 'nb', 'nl', 'pl', 'pt', 'ru', 'sl', 'sv', 'th', 'tr', 'uk', 'ur', 'vi', 'zh-cn', 'zh', 'zh-tw'];
  (function () {
    var menu = document.getElementById('langMenu');
    if (!menu) return;
    var key = function (b) { return String(b.getAttribute('data-lang')).toLowerCase(); };
    var rows = [].slice.call(menu.querySelectorAll('.lang-item[data-lang]'));
    rows.forEach(function (b) {
      var name = LANG_NAMES[key(b)];
      if (!name || b.querySelector('.lang-name')) return;
      [].slice.call(b.childNodes).forEach(function (n) { if (n.nodeType === 3) b.removeChild(n); });
      var span = document.createElement('span');
      span.className = 'lang-name';
      span.textContent = name;
      var flag = b.querySelector('.lang-flag');
      b.insertBefore(span, flag ? flag.nextSibling : b.firstChild);
    });
    rows.sort(function (a, b) { return LANG_ORDER.indexOf(key(a)) - LANG_ORDER.indexOf(key(b)); });
    rows.forEach(function (b) { menu.appendChild(b); });
  })();

  // kd-i18n.js sets a plain global. Falling back to an empty table means a page that somehow
  // loaded without it still renders in English rather than throwing on the first lookup.
  var I18N = (typeof window !== 'undefined' && window.I18N) ? window.I18N : {};
  if (!I18N.en) I18N.en = {};

  // The themes in the order of NAMED. Every language has the app's own names for them (ui_theme_names in kd-i18n.js),
  // which take the place of the English ones in the feature text, the word list and the screenshot captions.
  I18N.en.ui_theme_names = ['Dark', 'Light', 'Black', 'Bruised', 'Ectoplasm', 'Decay', 'Malaise', 'Sepulchre', 'Delirium', 'Mourning', 'Trash Polka', 'Exposure'];
  LANGS.forEach(function (l) {
    var dict = I18N[l], names = dict && dict.ui_theme_names;
    if (!names || l === 'en') return;
    // Hebrew joins its "and" to a Latin word with a hyphen, and to a Hebrew one directly.
    var english = new RegExp('(ו-)?\\b(' + I18N.en.ui_theme_names.join('|') + ')\\b', 'g');
    Object.keys(dict).forEach(function (key) {
      if (!/^(f6p|tk_115|kd_shot_\d+)$/.test(key)) return;
      var text = dict[key].replace(english, function (_, and, name) { return (and ? 'ו' : '') + names[I18N.en.ui_theme_names.indexOf(name)]; });
      // Chinese and Japanese have a space around a Latin word only.
      if (text !== dict[key]) dict[key] = text.replace(/([\u3040-\u30ff\u3400-\u9fff]) (?=[\u3040-\u30ff\u3400-\u9fff])/g, '$1');
    });
  });

  var i18nBooted = false;

  function applyLang(l) {
    if (LANGS.indexOf(l) < 0) l = 'en';
    // First call: snapshot the page's own English off the DOM, so switching back restores it
    // byte for byte and en never drifts from the markup.
    if (!i18nBooted) {
      all('[data-i18n]').forEach(function (el) {
        I18N.en[el.getAttribute('data-i18n')] = el.innerHTML;
      });
      i18nBooted = true;
    }
    var dict = I18N[l] || {};
    all('[data-i18n]').forEach(function (el) {
      var k = el.getAttribute('data-i18n');
      el.innerHTML = dict[k] || I18N.en[k] || el.innerHTML;
    });
    root.setAttribute('lang', l === 'zh-TW' ? 'zh-Hant' : (l === 'zh-CN' ? 'zh-Hans' : l));
    if (RTL[l]) root.setAttribute('dir', 'rtl'); else root.removeAttribute('dir');
    store('kcal-lang', l);
    var tog = $('langToggle');
    if (tog) tog.innerHTML = FLAGS[l] || FLAGS.en;
    all('.lang-item[data-lang]').forEach(function (b) {
      b.setAttribute('aria-pressed', b.getAttribute('data-lang') === l ? 'true' : 'false');
    });
    localizeChrome(l);
  }

  // ---- Chrome labels: tooltips, screen-reader names, hero labels, screenshot captions, title ----
  // The release script rewrites the hero facts by matching the plain English label spans, so
  // those labels carry no data-i18n and are translated here instead.
  var CHROME_EN = { ui_theme: 'Theme', ui_choose_theme: 'Choose theme', ui_accent: 'Accent color', ui_language: 'Language', ui_click: 'click me', ui_expand: 'Expand section', accent_label: 'accent:', mcp_gh: 'KillerMCP on GitHub' };
  CHROME_EN.ui_more = 'More';
  CHROME_EN.ui_store = 'Get Killendar from the Microsoft Store';
  CHROME_EN.ui_screenshot_expanded = 'Expanded Killendar screenshot';
  function chromeText(l, key, english) {
    var d = I18N[l] || {};
    return d[key] || CHROME_EN[key] || english;
  }
  function plain(html) {
    var holder = document.createElement('span');
    holder.innerHTML = html;
    return holder.textContent.trim();
  }
  function localizeChrome(l) {
    function label(selector, key, attribute) {
      all(selector).forEach(function (el) { el.setAttribute(attribute, chromeText(l, key)); });
    }
    label('.tb-store', 'ui_store', 'title');
    label('#lightbox', 'ui_screenshot_expanded', 'aria-label');
    label('.theme-toggle', 'ui_theme', 'title');
    label('.theme-toggle', 'ui_choose_theme', 'aria-label');
    label('.tgrp', 'ui_theme', 'aria-label');
    label('#accentToggle', 'ui_accent', 'title');
    label('#accentPop', 'ui_accent', 'aria-label');
    label('#langToggle', 'ui_language', 'title');
    label('#langToggle, .lang-switch', 'ui_language', 'aria-label');
    label('.tb-more-toggle', 'ui_more', 'aria-label');
    label('#verEgg', 'ui_click', 'title');
    label('.ol-chev', 'ui_expand', 'aria-label');
    label('.mcp-github', 'mcp_gh', 'title');
    label('.mcp-github', 'mcp_gh', 'aria-label');
    all('.acc[data-accent]').forEach(function (el) {
      var name = el.getAttribute('data-accent');
      el.title = chromeText(l, 'ui_' + name.toLowerCase(), name);
    });
    all('.acc-pop-label').forEach(function (el) { el.textContent = chromeText(l, 'accent_label'); });
    var dict = I18N[l] || {};
    all('.swatch[data-theme]').forEach(function (el) {
      el.title = (dict.ui_theme_names || I18N.en.ui_theme_names)[NAMED.indexOf(el.getAttribute('data-theme'))];
    });
    all('.hero-info .row .k, .b-facts .row .k').forEach(function (el) {
      if (!el.hasAttribute('data-en-label')) el.setAttribute('data-en-label', el.textContent.trim());
      var english = el.getAttribute('data-en-label');
      el.textContent = dict['ui_' + english] || english;
    });
    all('.sb-thumb').forEach(function (button, index) {
      var image = button.querySelector('img');
      if (!button.hasAttribute('data-en-desc')) button.setAttribute('data-en-desc', button.title);
      var text = dict['kd_shot_' + (index + 1)] || button.getAttribute('data-en-desc');
      button.title = text; button.setAttribute('aria-label', text);
      if (image) { image.alt = text; image.title = text; }
    });
    all('.shotfade img[data-en-desc], .fx-shot img[data-en-desc]').forEach(function (image) {
      var text = dict['kd_shot_' + image.getAttribute('data-idx')] || image.getAttribute('data-en-desc');
      image.alt = text; image.title = text;
      var shot = image.closest('.fx-shot');
      if (shot) shot.setAttribute('aria-label', text);
    });
    if (!root.hasAttribute('data-en-title')) root.setAttribute('data-en-title', document.title);
    var title = root.getAttribute('data-en-title');
    var page = location.pathname.split('/').pop();
    if (l !== 'en') {
      var words = /^about/.test(page) ? dict.navAbout : /^technical/.test(page) ? dict.navTech :
        /^privacy/.test(page) ? dict.title_privacy : /^mcp/.test(page) ? '' : dict.title_home;
      if (words) title = 'Killendar | ' + plain(words);
    }
    document.title = title;
  }

  function eggText() {
    var l = read('kcal-lang') || 'en';
    return (I18N[l] && I18N[l].egg) ||
      'Your calendar. Your file. Your password.';
  }

  function defaultLang() {
    var saved = read('kcal-lang');
    if (saved && LANGS.indexOf(saved) >= 0) return saved;
    var nav = (navigator.language || 'en');
    if (/^zh\b/i.test(nav)) return (/tw|hk|hant/i.test(nav)) ? 'zh-TW' : 'zh-CN';
    var two = nav.slice(0, 2).toLowerCase();
    // iw and in are Hebrew's and Indonesian's old ISO codes, which some systems still report.
    two = { iw: 'he', 'in': 'id' }[two] || two;
    return LANGS.indexOf(two) >= 0 ? two : 'en';
  }

  // ---- Boot ----

  all('.swatch[data-theme]').forEach(function (b) {
    b.addEventListener('click', function () { pickTheme(b.getAttribute('data-theme')); });
  });
  all('.acc').forEach(function (b) {
    b.addEventListener('click', function () { pickAccent(b.getAttribute('data-accent')); });
  });

  var tog = $('accentToggle'), pop = $('accentPop');
  if (tog && pop) {
    tog.addEventListener('click', function (e) {
      e.stopPropagation();
      var opening = pop.hidden;
      pop.hidden = !opening;
      tog.setAttribute('aria-expanded', opening ? 'true' : 'false');
    });
    pop.addEventListener('click', function (e) { e.stopPropagation(); });
    document.addEventListener('click', function () {
      pop.hidden = true; tog.setAttribute('aria-expanded', 'false');
    });
    document.addEventListener('keydown', function (e) {
      if (e.key === 'Escape') { pop.hidden = true; tog.setAttribute('aria-expanded', 'false'); }
    });
  }

  // Language menu: KillerPDF's manners verbatim - picking a language also closes the menu.
  var ltog = $('langToggle'), lmenu = $('langMenu');
  function closeLangMenu() {
    if (lmenu) { lmenu.hidden = true; if (ltog) ltog.setAttribute('aria-expanded', 'false'); }
  }
  if (ltog && lmenu) {
    ltog.addEventListener('click', function (e) {
      e.stopPropagation();
      var willOpen = lmenu.hidden;
      lmenu.hidden = !willOpen;
      ltog.setAttribute('aria-expanded', willOpen ? 'true' : 'false');
    });
    all('.lang-item[data-lang]').forEach(function (b) {
      b.addEventListener('click', function () { applyLang(b.getAttribute('data-lang')); closeLangMenu(); });
    });
    document.addEventListener('click', function (e) {
      if (!lmenu.hidden && !e.target.closest('.lang-switch')) closeLangMenu();
    });
    document.addEventListener('keydown', function (e) {
      if (e.key === 'Escape') closeLangMenu();
    });
  }

  wireScreenshots();
  wireStrip();
  wireLightbox();
  wireOutline();
  wireEgg();
  applyTheme(theme());
  applyLang(defaultLang());
})();
/* Top bar fit: the bar never wraps. When it runs out of room, the navigation links move into a More
   menu from the end, then the Download button drops its label, and last the icons after it join the
   menu from the end. Android's goes only after everything has moved closer together, and the Store's is the
   last one to leave. Re-measured on resize, font load and language changes. */
(function () {
  var bar = document.querySelector('.topbar');
  if (!bar || !window.MutationObserver) return;
  var nav = bar.querySelector('.tb-nav');
  var more = document.createElement('div');
  more.className = 'tb-more';
  more.hidden = true;
  var btn = document.createElement('button');
  btn.type = 'button';
  btn.className = 'tb-more-toggle';
  btn.setAttribute('aria-haspopup', 'true');
  btn.setAttribute('aria-expanded', 'false');
  var moreLang = document.documentElement.getAttribute('lang');
  moreLang = moreLang === 'zh-Hant' ? 'zh-TW' : moreLang === 'zh-Hans' ? 'zh-CN' : moreLang;
  var moreDict = window.I18N && window.I18N[moreLang];
  btn.setAttribute('aria-label', moreDict && moreDict.ui_more ? moreDict.ui_more : 'More');
  btn.innerHTML = '<svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="5" cy="12" r="2"/><circle cx="12" cy="12" r="2"/><circle cx="19" cy="12" r="2"/></svg>';
  var menu = document.createElement('div');
  menu.className = 'lang-menu tb-more-menu';
  menu.hidden = true;
  more.appendChild(btn);
  more.appendChild(menu);
  if (nav && nav.parentNode === bar) bar.insertBefore(more, nav.nextSibling); else bar.appendChild(more);

  function mark(el) {
    if (!el) return null;
    var m = document.createComment('tb-slot');
    el.parentNode.insertBefore(m, el.nextSibling);
    return { el: el, slot: m };
  }
  var links = nav ? [].slice.call(nav.children).map(mark) : [];
  var extras = [].slice.call(bar.querySelectorAll('.tb-store, .tb-linux, .tb-android, .tb-mcp-link')).filter(function (e) { return e.parentNode === bar; }).map(mark);
  // The Store button is the last to leave the bar, and on a phone Android's icon the last before it.
  function named(name) { return extras.filter(function (m) { return m.el.classList.contains(name); })[0]; }
  var android = named('tb-android'), store = named('tb-store');
  var all = links.concat(extras);
  var busy = false;

  // The items are measured against the bar's own padding. A bar that is too full spills over on both sides
  // on a phone, and scrollWidth counts only one of them and, in Chrome, none of the padding.
  function over() {
    var box = bar.getBoundingClientRect(), style = getComputedStyle(bar), scale = box.width / bar.offsetWidth || 1;
    var left = box.left + parseFloat(style.paddingLeft) * scale - 1, right = box.right - parseFloat(style.paddingRight) * scale + 1;
    return [].some.call(bar.children, function (c) {
      var r = c.getBoundingClientRect();
      // An open menu hangs under the bar and takes no room in it.
      return r.width > 0 && (r.left < left || r.right > right) && getComputedStyle(c).position !== 'absolute';
    });
  }
  function close() { menu.hidden = true; btn.setAttribute('aria-expanded', 'false'); }
  function fit() {
    busy = true;
    close();
    all.forEach(function (m) { m.slot.parentNode.insertBefore(m.el, m.slot); });
    bar.classList.remove('tb-dl-icon', 'tb-tight');
    more.hidden = true;
    if (over()) {
      more.hidden = false;
      for (var i = links.length - 1; i >= 0 && over(); i--) menu.insertBefore(links[i].el, menu.firstChild);
      if (over()) bar.classList.add('tb-dl-icon');
      for (var j = extras.length - 1; j >= 0 && over(); j--) if (extras[j] !== android && extras[j] !== store) menu.appendChild(extras[j].el);
      if (over()) bar.classList.add('tb-tight');
      if (android && over()) menu.appendChild(android.el);
      if (store && over()) menu.appendChild(store.el);
      extras.forEach(function (m) { if (m.el.parentNode === menu) menu.appendChild(m.el); });
      if (!menu.children.length) more.hidden = true;
    }
    observer.takeRecords();
    busy = false;
  }
  var queued = false;
  function queue() {
    if (queued) return;
    queued = true;
    requestAnimationFrame(function () { queued = false; fit(); });
  }
  var observer = new MutationObserver(function () { if (!busy) queue(); });
  observer.observe(bar, { subtree: true, childList: true, characterData: true });
  window.addEventListener('resize', queue);
  // Logos, flags and fonts change widths without a DOM change, so watch every item's size too.
  if (window.ResizeObserver) {
    // What is in the More menu gets its size when the menu opens, and measuring again would close it.
    var sizes = new ResizeObserver(function (seen) { if (!busy && seen.some(function (s) { return !menu.contains(s.target); })) queue(); });
    sizes.observe(bar);
    [].forEach.call(bar.children, function (c) { sizes.observe(c); });
  }
  window.addEventListener('load', queue);
  if (document.fonts && document.fonts.ready) document.fonts.ready.then(queue);
  btn.addEventListener('click', function (e) {
    e.stopPropagation();
    var open = menu.hidden;
    menu.hidden = !open;
    btn.setAttribute('aria-expanded', open ? 'true' : 'false');
  });
  document.addEventListener('click', function (e) { if (!menu.hidden && !more.contains(e.target)) close(); });
  document.addEventListener('keydown', function (e) { if (e.key === 'Escape' && !menu.hidden) { close(); btn.focus(); } });
  fit();
})();
/* Film Grain: the same switch as the app's theme menu and KillerTools, on the family Alt+Shift+G chord.
   On by default; off sets data-grain="off", which empties --grain on every grained surface. */
(function () {
  'use strict';
  var root = document.documentElement;
  var KEY = 'film-grain';
  var LABELS = {
    en: 'Film Grain', bn: 'ফিল্ম গ্রেইন', cs: 'Filmové zrno', de: 'Filmkorn', es: 'Grano de película',
    fr: 'Grain de film', hu: 'Filmszemcse', it: 'Grana pellicola', ja: 'フィルムグレイン',
    kk: 'Пленка түйіршігі', nb: 'Filmkorn', no: 'Filmkorn', pl: 'Ziarno filmowe', pt: 'Granulação de filme',
    ru: 'Зернистость плёнки', sl: 'Filmska zrnatost', tr: 'Film greni', uk: 'Зернистість плівки',
    vi: 'Hạt phim', 'zh-hant': '底片顆粒', 'zh-hans': '胶片颗粒', sv: 'Filmkorn', ko: '필름 그레인',
    ar: 'حبيبات الفيلم', he: 'גרגר פילם', fa: 'دانه فیلم', ur: 'فلمی دانے', hi: 'फ़िल्म ग्रेन', id: 'Butiran Film',
    nl: 'Filmkorrel', th: 'เกรนฟิล์ม'
  };
  var box = null, text = null;
  function apply(on) {
    root.setAttribute('data-grain', on ? 'on' : 'off');
    if (box) box.checked = on;
  }
  function set(on) {
    apply(on);
    try { localStorage.setItem(KEY, on ? 'on' : 'off'); } catch (e) {}
  }
  function label() {
    var lang = (root.getAttribute('lang') || 'en').toLowerCase();
    if (lang.indexOf('zh') === 0) lang = /hant|tw|hk/.test(lang) ? 'zh-hant' : 'zh-hans';
    else lang = lang.split('-')[0];
    return LABELS[lang] || LABELS.en;
  }
  function localize() {
    if (!text) return;
    text.textContent = label();
    text.parentNode.title = label() + ' (Alt+Shift+G)';
  }
  var saved = 'on';
  try { saved = localStorage.getItem(KEY) || 'on'; } catch (e) {}
  apply(saved !== 'off');

  var group = document.querySelector('.topbar .tgrp');
  if (group) {
    var sep = document.createElement('div');
    sep.className = 'tgrp-sep';
    sep.setAttribute('aria-hidden', 'true');
    var row = document.createElement('label');
    row.className = 'tgrp-grain';
    box = document.createElement('input');
    box.type = 'checkbox';
    box.checked = saved !== 'off';
    box.addEventListener('change', function () { set(box.checked); });
    text = document.createElement('span');
    row.appendChild(box);
    row.appendChild(text);
    group.appendChild(sep);
    group.appendChild(row);
    localize();
    new MutationObserver(localize).observe(root, { attributes: true, attributeFilter: ['lang'] });
  }
  document.addEventListener('keydown', function (e) {
    if (e.altKey && e.shiftKey && !e.ctrlKey && !e.metaKey && e.code === 'KeyG') {
      e.preventDefault();
      if (!e.repeat) set(root.getAttribute('data-grain') === 'off');
    }
  });
})();

/* Checksums: the hero's button opens the dialog with every download's SHA-256. Escape and the Close
   button are the dialog's own; a click on the dimmed page around it closes it too. */
(function () {
  var dialog = document.getElementById('sums');
  if (!dialog || typeof dialog.showModal !== 'function') return;
  document.querySelectorAll('.sums-open').forEach(function (button) {
    button.addEventListener('click', function () { dialog.showModal(); });
  });
  dialog.addEventListener('click', function (e) {
    if (e.target !== dialog) return;
    var box = dialog.getBoundingClientRect();
    var inside = e.clientX >= box.left && e.clientX <= box.right && e.clientY >= box.top && e.clientY <= box.bottom;
    if (!inside) dialog.close();
  });
})();
