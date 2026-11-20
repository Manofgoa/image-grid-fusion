using System.Globalization;
using System.Windows.Forms;
using ImageGridFusion.Composition;
using ImageGridFusion.UI;

namespace ImageGridFusion.Tests.UI;

// The tabs' access keys (workfiles/20261120-effect-tab-shortcuts.md).
[TestClass]
public sealed class TabAccessKeysTests
{
    private static readonly string[] Languages = ["en-US", "fr-FR"];

    [TestInitialize]
    [TestCleanup]
    public void UseEnglish() => CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");

    [TestMethod]
    public void EveryTabHasALetterOfItsLabelInEachLanguage()
    {
        foreach (var language in Languages)
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
            foreach (var effect in Enum.GetValues<ImageEffect>())
            {
                AssertLetterOfLabel(TabAccessKeys.KeyOf(effect), MainForm.EffectTitle(effect), language);
            }

            foreach (var effect in Enum.GetValues<GlobalEffect>())
            {
                AssertLetterOfLabel(TabAccessKeys.KeyOf(effect), MainForm.GlobalEffectTitle(effect), language);
            }
        }
    }

    [TestMethod]
    public void TheLettersAreUniqueWithinAToolbarInEachLanguage()
    {
        foreach (var language in Languages)
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
            var cells = Enum.GetValues<ImageEffect>().Select(TabAccessKeys.KeyOf).ToList();
            var globals = Enum.GetValues<GlobalEffect>().Select(TabAccessKeys.KeyOf).ToList();
            Assert.AreEqual(cells.Count, cells.Distinct().Count(), $"{language}: {string.Concat(cells)}");
            Assert.AreEqual(globals.Count, globals.Distinct().Count(), $"{language}: {string.Concat(globals)}");
        }
    }

    [TestMethod]
    public void AltAndALetterSelectACellEffectsTab()
    {
        Assert.AreEqual(ImageEffect.Crop, TabAccessKeys.CellEffectFor(Keys.Alt | Keys.C));
        Assert.AreEqual(ImageEffect.Cutout, TabAccessKeys.CellEffectFor(Keys.Alt | Keys.T));
        Assert.IsNull(TabAccessKeys.GlobalEffectFor(Keys.Alt | Keys.C));
    }

    [TestMethod]
    public void AltShiftAndALetterSelectAGlobalTab()
    {
        Assert.AreEqual(GlobalEffect.Fade, TabAccessKeys.GlobalEffectFor(Keys.Alt | Keys.Shift | Keys.D));
        Assert.AreEqual(GlobalEffect.Cascade, TabAccessKeys.GlobalEffectFor(Keys.Alt | Keys.Shift | Keys.C));
        Assert.IsNull(TabAccessKeys.CellEffectFor(Keys.Alt | Keys.Shift | Keys.C));
    }

    [TestMethod]
    public void TheLettersFollowTheUiLanguage()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr-FR");
        Assert.AreEqual(ImageEffect.Crop, TabAccessKeys.CellEffectFor(Keys.Alt | Keys.R));
        Assert.AreEqual(ImageEffect.Colors, TabAccessKeys.CellEffectFor(Keys.Alt | Keys.C));
        Assert.AreEqual(GlobalEffect.Soundtrack, TabAccessKeys.GlobalEffectFor(Keys.Alt | Keys.Shift | Keys.B));
    }

    [TestMethod]
    public void OtherModifiersOrKeysSelectNothing()
    {
        Assert.IsNull(TabAccessKeys.CellEffectFor(Keys.C));
        Assert.IsNull(TabAccessKeys.CellEffectFor(Keys.Control | Keys.C));
        Assert.IsNull(TabAccessKeys.CellEffectFor(Keys.Control | Keys.Alt | Keys.C));
        Assert.IsNull(TabAccessKeys.GlobalEffectFor(Keys.Control | Keys.Alt | Keys.Shift | Keys.C));
        Assert.IsNull(TabAccessKeys.CellEffectFor(Keys.Alt | Keys.D1));
        Assert.IsNull(TabAccessKeys.CellEffectFor(Keys.Alt | Keys.Menu));
        // No tab of the English cell effects holds a Q.
        Assert.IsNull(TabAccessKeys.CellEffectFor(Keys.Alt | Keys.Q));
    }

    [TestMethod]
    public void TheFirstOccurrenceIsUnderlinedIgnoringCaseAndAccents()
    {
        Assert.AreEqual(1, TabAccessKeys.UnderlineIndex("Rotation", 'O'));
        Assert.AreEqual(0, TabAccessKeys.UnderlineIndex("Détourage", 'D'));
        Assert.AreEqual(1, TabAccessKeys.UnderlineIndex("Détourage", 'E'));
        Assert.AreEqual(3, TabAccessKeys.UnderlineIndex("Seams", 'M'));
        Assert.AreEqual(-1, TabAccessKeys.UnderlineIndex("Zoom", 'Q'));
    }

    [TestMethod]
    public void ThePrefixMarksTheUnderlinedCharacterAndDoublesTheLabelsOwnAmpersands()
    {
        Assert.AreEqual("R&otation", TabAccessKeys.WithPrefix("Rotation", 1));
        Assert.AreEqual("A && &B", TabAccessKeys.WithPrefix("A & B", 4));
    }

    [TestMethod]
    public void TheTooltipNamesTheShortcutWithEnglishKeyNames()
    {
        Assert.AreEqual("Alt+C", TabAccessKeys.Shortcut('C', global: false));
        Assert.AreEqual("Alt+Shift+D", TabAccessKeys.Shortcut('D', global: true));
    }

    private static void AssertLetterOfLabel(char key, string label, string language)
    {
        Assert.IsTrue(key is >= 'A' and <= 'Z', $"{language}: {label} has no letter A to Z ({(int)key})");
        Assert.IsTrue(TabAccessKeys.UnderlineIndex(label, key) >= 0, $"{language}: {key} is not a letter of {label}");
    }
}
