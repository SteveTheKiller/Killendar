using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Killendar.Services;
using Xunit;

namespace Killendar.Screens.Tests
{
    /// <summary>A question that deletes or discards: a red trash can alone at the start of the card, and the others at its end.</summary>
    public sealed class DeleteQuestionTests
    {
        private static void Busy() => Phone.Calendar("Family", null, Phone.At(13, 15, "Show", category: "Blue"));

        private static Color? FaceOf(Phone phone, string name) =>
            ((TemplatedControl)phone.Find(name)).Background is ISolidColorBrush { Color.A: > 0 } brush ? brush.Color : null;

        // A Killer icon's shape, or 98SE's lines.
        private static Color IconOf(Phone phone, string name)
        {
            var parts = phone.Find(name).GetVisualDescendants().ToList();
            return ((ISolidColorBrush)(parts.OfType<KillerIcon>().FirstOrDefault()?.Body ?? parts.OfType<Avalonia.Controls.Shapes.Path>().First().Stroke!)).Color;
        }

        // The red the Windows app's themes write words in.
        [Theory]
        [InlineData("Dark", "#FF6666")]
        [InlineData("Light", "#A81C1C")]
        [InlineData("98SE", "#A81C1C")]
        [InlineData("Black", "#E04444")]
        [InlineData("TrashPolka", "#E04444")]
        [InlineData("Mourning", "#FFA4A3")]
        public Task TheAnswerThatDeletesIsRed(string theme, string ink) => Phone.Run(phone =>
        {
            var w = phone.App.Kit.W;
            var answer = Dialogs.Ask(phone.App, w.Of("Cat_DeleteHead", "Blue"), w["Cat_DeleteBody"], "trash", w["Btn_Delete"]);
            phone.Settle();
            phone.Picture($"delete-{theme}");
            Assert.Equal(Color.Parse(ink), IconOf(phone, w["Btn_Delete"]));
            Assert.Null(FaceOf(phone, w["Btn_Delete"]));
            Assert.Null(FaceOf(phone, w["Btn_Cancel"]));
            Assert.Empty(phone.Find(w["Btn_Delete"]).GetVisualDescendants().OfType<TextBlock>());
            // The Windows app's cards cast no shadow in 98SE.
            Assert.Equal(theme != "98SE", ((Dialog)phone.App.Front!).Card.BoxShadow.Count > 0);

            // Enter on a real keyboard never deletes by itself.
            phone.Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            phone.Window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            phone.Settle();
            Assert.False(answer.IsCompleted && answer.Result);
            phone.App.CloseAll();

            // A question that deletes nothing keeps the accent.
            _ = Dialogs.Ask(phone.App, w["Dlg_UnsavedDraftHead"], null, "tick", w["Btn_Save"]);
            phone.Settle();
            Assert.Null(FaceOf(phone, w["Btn_Save"]));
            Assert.Equal(phone.App.Kit.P.Color("PrimaryBrush"), IconOf(phone, w["Btn_Save"]));
        }, () => { Busy(); Settings.Set("Theme", theme); });

        [Fact]
        public async Task ATapOnDeleteDeletes()
        {
            await Phone.Run(async phone =>
            {
                var w = phone.App.Kit.W;
                var answer = Dialogs.Ask(phone.App, "Blue?", null, "trash", w["Btn_Delete"]);
                phone.Settle();
                phone.Tap(w["Btn_Delete"]);
                phone.Settle();
                Assert.True(await answer);
            }, Busy);
        }

        [Fact]
        public Task TheWholeQuestionFitsAPhoneOnItsSide() => Phone.Run(phone =>
        {
            var w = phone.App.Kit.W;
            _ = Dialogs.Ask(phone.App, w.Of("Cat_DeleteHead", "Blue"), w["Cat_DeleteBody"], "trash", w["Btn_Delete"]);
            phone.Settle();
            phone.Picture("delete-landscape");
            foreach (string key in new[] { "Btn_Cancel", "Btn_Delete" })
            {
                var button = phone.Find(w[key]);
                Assert.True(new Rect(0, 0, 720, 360).Contains(new Rect(button.TranslatePoint(default, phone.Window)!.Value, button.Bounds.Size)), key);
            }
        }, () => { Busy(); Settings.Set("Theme", "Black"); }, 720, 360);

        // A phone on its side has its camera on the left or on the right, whichever way the text runs.
        [Theory]
        [InlineData("EnUS", 48, 0)]
        [InlineData("EnUS", 0, 48)]
        [InlineData("Ar", 48, 0)]
        [InlineData("Ar", 0, 48)]
        public Task PagesAndCardsStayClearOfACameraAtTheSide(string language, int left, int right) => Phone.Run(phone =>
        {
            var w = phone.App.Kit.W;
            phone.Host.Edges = new(left, 0, right, 0);
            phone.App.ApplyFullScreen();
            phone.Settle();
            var clear = new Rect(left, 0, phone.Window.Width - left - right, phone.Window.Height);
            string wrong = "";
            void Look(string what, Control c)
            {
                var at = new Rect(c.TranslatePoint(default, phone.Window)!.Value, c.TranslatePoint(new(c.Bounds.Width, c.Bounds.Height), phone.Window)!.Value).Normalize();
                if (!clear.Contains(at)) wrong += $"{what} is at {at}, outside {clear}\n";
            }
            phone.App.Show(new SettingsPage(phone.App));
            phone.Settle();
            phone.Picture($"camera-page-{language}-{left}");
            Look("The way back", phone.Find(w["Phone_Back"]));
            phone.App.CloseAll();
            _ = Dialogs.Ask(phone.App, w.Of("Cat_DeleteHead", "Blue"), w["Cat_DeleteBody"], "trash", w["Btn_Delete"]);
            phone.Settle();
            phone.Picture($"camera-card-{language}-{left}");
            Look("The card", ((Dialog)phone.App.Front!).Card);
            Assert.True(wrong == "", wrong);
        }, () => { Busy(); Options.Set("FullScreen", true); Settings.Set("Theme", "Light"); Settings.Set("Locale", language); }, 640, 360);

        // A thumb that means one of the two answers can't reach the other, in every language.
        [Fact]
        public async Task CancelIsFarFromTheAnswerThatDeletesInEveryLanguage()
        {
            foreach (var (language, _) in Words.Languages)
                await Phone.Run(phone =>
                {
                    var w = phone.App.Kit.W;
                    _ = Dialogs.Ask(phone.App, "Blue?", null, "trash", w["Btn_Delete"]);
                    phone.Settle();
                    Rect On(Control c) => new Rect(c.TranslatePoint(default, phone.Window)!.Value,
                        c.TranslatePoint(new(c.Bounds.Width, c.Bounds.Height), phone.Window)!.Value).Normalize();
                    Rect all = On(((Dialog)phone.App.Front!).Card), no = On(phone.Find(w["Btn_Cancel"])), yes = On(phone.Find(w["Btn_Delete"]));
                    string where = $"{language}: {no} {yes} in {all}";
                    bool turned = phone.App.FlowDirection == FlowDirection.RightToLeft;
                    Assert.True(no.Width >= 48 && no.Height >= 48 && yes.Width >= 48 && yes.Height >= 48, where);
                    Assert.True(turned ? all.Right - yes.Right < 24 && no.X - all.X < 24 : yes.X - all.X < 24 && all.Right - no.Right < 24, where);
                    Assert.True((turned ? yes.X - no.Right : no.X - yes.Right) >= 100, where);
                    if (turned) phone.Picture($"delete-{language}");
                }, () => { Busy(); Settings.Set("Theme", "Light"); Settings.Set("Locale", language); });
        }

        // An appointment left with changes: Discard alone, then Keep editing and Save.
        [Theory]
        [InlineData("Dark", "EnUS")]
        [InlineData("98SE", "De")]
        [InlineData("Light", "Ar")]
        public Task DiscardStandsAloneInTheQuestionAboutChanges(string theme, string language) => Phone.Run(phone =>
        {
            var w = phone.App.Kit.W;
            var page = new EditorPage(phone.App, Draft.New(phone.App.Store, new DateTime(2026, 12, 14, 9, 0, 0)));
            phone.App.Show(page);
            page.Draft.Title = "Another title";
            page.Leave();
            phone.Settle();
            phone.Picture($"discard-{theme}-{language}");
            double X(string key) => phone.Find(w[key]).TranslatePoint(new(phone.Find(w[key]).Bounds.Width / 2, 0), phone.Window)!.Value.X;
            double[] at = [X("Btn_Discard"), X("Btn_KeepEditing"), X("Btn_Save")];
            if (language == "Ar") at = [.. at.Select(x => 1000 - x)];
            Assert.True(at[1] - at[0] >= 100 && at[2] > at[1], string.Join(", ", at));
            Assert.Equal(phone.App.Kit.P.DangerWords, IconOf(phone, w["Btn_Discard"]));
        }, () => { Busy(); Settings.Set("Theme", theme); Settings.Set("Locale", language); });
    }
}
