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
w.follow_named()
LOAD=w.load; LIFTS=[]
def level(p):
    # Every Y="-5" lifts a wordmark whose block has margins of -18 and -22. Avalonia won't make the block shorter than those 40, where WPF
    # makes it 30, so its text already starts 5 higher. Measured against Windows at 100 to 200%. DialogChrome centers its text, so it keeps its -5.
    e=LOAD(p)
    for t in e.getElementsByTagName('TranslateTransform'):
        if t.getAttribute('Y')=='-5': t.setAttribute('Y','-1.1' if p.startswith('Shell/') else '-0.4'); LIFTS.append(p); w.hand['wordmark lift']+=1
    return e
w.load=level
w.run('Controls.xaml (used part)',lambda:w.dictionary('Controls/Controls.xaml',CONTROLS))
# A style cannot name an element of the template it styles, so the caption finds the chip's face as its nearest Border.
# Windows contrast themes have no Linux counterpart, so the view tabs' two styles for them go.
w.run('AppStyles.xaml',but(lambda:w.dictionary('Controls/AppStyles.xaml'),('<Binding Path="Background" ElementName="border"/>','<Binding Path="Background" RelativeSource="{RelativeSource AncestorType=Border}"/>'),
 ('''    <Style Selector="^[a11y:HighContrastResources.IsActive=True] /template/ controls|TabSurfaceBorder#tabBd">
      <Setter Property="MenuBackground" Value="{DynamicResource TabInactiveBrush}"/>
    </Style>
''',''),
 ('''    <Style Selector="^[a11y:HighContrastResources.IsActive=True][CommandParameter=selected] /template/ Border#tabAccentLine">
      <Setter Property="c:Wpf.Visibility" Value="Visible"/>
    </Style>
''','')))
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
w.run('ConfirmDialog.xaml',lambda:w.dialog('Controls/ConfirmDialog'))
w.run('dialogs',lambda:[w.dialog('Controls/'+d) for d in('PasswordDialog','AppSettingsDialog','CategoriesDialog','KillendarsDialog','QuickAddDialog','SearchDialog','FreeTimeDialog','RemindersWindow','FileDialog')])
w.run('parts',lambda:(w.write('Controls/DialogTitleBar.axaml',w.control(w.begin('Controls/DialogTitleBar'))),w.hooks('Controls/DialogTitleBar','Killendar.Controls','DialogTitleBar',True)))
if len(LIFTS)!=5: raise SystemExit('translate: expected 5 wordmark lifts (title bar, What\'s New, two dialogs, the dialog title bar), found %s'%LIFTS)
w.report()
