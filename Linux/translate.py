"""Translates Killendar's WPF XAML into Linux/gen. Run it before every Linux build.
The translator itself is the family's, in Kit/wpf2ava.py; this file holds only what is Killendar's."""
import os, re, sys
sys.dont_write_bytecode=True
sys.path.insert(0,os.path.join(os.path.dirname(os.path.abspath(__file__)),'Kit'))
import wpf2ava as w
w.configure()
import words
def _languages():
    real=w.write
    def write(p,s): real(p,words.said(os.path.basename(p)[:-6],s) if p.startswith('Strings/') else s)
    w.write=write
    try: w.themes_and_languages()
    finally: w.write=real
_languages()
CONTROLS={'WordmarkFont','WordmarkAccentFont','BrandSansFont','PrimaryButton','OutlineButton','BareButton','DarkTextBox','TextBox','DialogPickerTextBox','ComboBox','ComboBoxItem','DarkComboItem','DarkComboBox',
 'PickerPlaceRow','PickerRow','PickerName','PickerMeta','PickerViewBtn','PickerColBtn','RowTemplate','IconTemplate','DetailsTemplate','PanelStack','PanelListCols','PanelIconGrid','DarkDataGridRow','DarkDataGridCell',
 'RailButton','ChromeButton','ChromeCloseButton','SurfaceButton','MenuGlyph','MenuIcon','CardMenu','CardSlot','CardLabel','CardCaptionWidth','CardQuickButton','CardSwatch','CardSegment','CardToggle','OverlayCloseButton',
 'ToolbarButton','CheckBox','RadioButton','ThemeRadio','ThemeCheck','AccentDot','PanelMenuItem','DialogCard','Card','DangerRed','WarningAmber','InfoBlue','KsToggle','TitleNameButton','FlyoutCard','FlyoutGrain',
 'MenuRowButton','SidebarResizeGrip','SidebarFadeBase','SidebarFadeTop','SidebarFadeBottom','RailButtonHost','CheckRow','DangerCloseButton',
 'ScrollCueBase','ScrollTopCue','ScrollBottomCueBrush','ScrollBottomCue','ScrollLeftCueBrush','ScrollLeftCue','ScrollRightCue'}
def rewritten(*pairs):
    """Changes the text of a translated file as it is written; a pair that no longer matches stops the build."""
    real=w.write
    def write(p,s):
        if p.endswith('.axaml'):
            for a,b in pairs:
                if a not in s: raise SystemExit('translate: %s no longer has %s'%(p,a))
                s=s.replace(a,b); w.hand['rewritten']+=1
        real(p,s)
    return write
def but(f,*pairs):
    def go():
        real=w.write; w.write=rewritten(*pairs)
        try: f()
        finally: w.write=real
    return go
FOLLOWS={'Content','Text','Foreground','Background','BorderBrush','BorderThickness','CornerRadius','Margin','Padding','FontFamily','FontSize','Fill'}
def follow(s):
    """Named elements outside templates and styles take their theme references through c:Wpf.Follow."""
    depth=0; out=[]
    for part in re.split(r'(<[^<>]*>)',s):
        m=re.match(r'<(/?)(\w+:)?(ControlTemplate|DataTemplate|Style|ControlTheme)\b',part)
        if m and not part.endswith('/>'): depth+=-1 if m.group(1) else 1
        elif depth==0 and part.startswith('<') and re.search(r'\sx?:?Name="',part):
            refs=[(k,v) for k,v in re.findall(r'\s(\w+)="\{DynamicResource ([^}"]+)\}"',part) if k in FOLLOWS]
            if refs:
                for k,v in refs: part=part.replace(' %s="{DynamicResource %s}"'%(k,v),'',1)
                cut=-2 if part.endswith('/>') else -1
                part=part[:cut]+' c:Wpf.Follow="%s"'%';'.join('%s=%s'%r for r in refs)+part[cut:]; w.auto['followed']+=len(refs)
        out.append(part)
    return ''.join(out)
_write=w.write
def _followed(p,s):
    if p.endswith('.axaml') and not s.lstrip().startswith('<ResourceDictionary') and 'Controls/Controls' not in p and 'AppStyles' not in p and 'Themes' not in p and 'Strings' not in p: s=follow(s)
    _write(p,s)
w.write=_followed
w.run('Controls.xaml (used part)',lambda:w.dictionary('Controls/Controls.xaml',CONTROLS))
# A style cannot name an element of the template it styles, so the caption finds the chip's face as its nearest Border.
w.run('AppStyles.xaml',but(lambda:w.dictionary('Controls/AppStyles.xaml'),('<Binding Path="Background" ElementName="border"/>','<Binding Path="Background" RelativeSource="{RelativeSource AncestorType=Border}"/>')))
def main_window():
    load=w.load
    def named(p):
        e=load(p)
        for g in e.getElementsByTagName('Grid'):   # the Linux frame drags the window by it
            if g.getAttribute('Background')=='{DynamicResource TitleBarBrush}' and g.getAttribute('Grid.Row')=='0': g.setAttribute('x:Name','TitleBarGrid'); break
        # The ink is drawn by a Border here, so a grid that carries it gets one behind its content.
        for g in list(e.getElementsByTagName('Grid')):
            if not g.getAttribute('icons:ThemeMotif.Part'): continue
            face=e.ownerDocument.createElement('Border'); face.setAttribute('IsHitTestVisible','False')
            for side in('Row','Column'): face.setAttribute('Grid.%sSpan'%side,'99')
            for k in('Background','icons:ThemeMotif.Part','icons:ThemeMotif.BaseBrush'):
                if g.hasAttribute(k): face.setAttribute(k,g.getAttribute(k)); g.removeAttribute(k)
            if face.hasAttribute('Background'): g.setAttribute('Background','Transparent')
            g.insertBefore(face,next(k for k in w.kids(g) if not k.tagName.startswith('Grid.'))); w.hand['ink behind a grid']+=1
        for r in w.kids(e):   # the shortcut list scrolls with the kit's own viewer
            if r.tagName=='Window.Resources': e.removeChild(r)
        for s in e.getElementsByTagName('ScrollViewer'):
            if s.getAttribute('Style')=='{StaticResource OverlayScrollViewer}': s.setAttribute('Style','{StaticResource ShadowScrollViewer}')
        return e
    w.load=named; w.window('Shell/MainWindow'); w.load=load
w.run('MainWindow.xaml',main_window)
w.run('MonthView.xaml',lambda:(w.write('Views/MonthView.axaml',w.control(w.begin('Views/MonthView'))),w.hooks('Views/MonthView','Killendar.Views','MonthView',True)))
w.run('ConfirmDialog.xaml',but(lambda:w.dialog('Controls/ConfirmDialog'),('  <Border.Effect>','  <controls:PickerBorder.Effect>'),('  </Border.Effect>','  </controls:PickerBorder.Effect>')))
w.run('dialogs',lambda:[w.dialog('Controls/'+d) for d in('PasswordDialog','AppSettingsDialog','CategoriesDialog','KillendarsDialog','QuickAddDialog','SearchDialog','FreeTimeDialog','RemindersWindow','FileDialog')])
w.run('parts',lambda:(w.write('Controls/DialogTitleBar.axaml',w.control(w.begin('Controls/DialogTitleBar'))),w.hooks('Controls/DialogTitleBar','Killendar.Controls','DialogTitleBar',True)))
w.report()
