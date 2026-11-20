using System.Text;
using ImageGridFusion.Composition;
using ImageGridFusion.Resources;

namespace ImageGridFusion.UI;

/// <summary>
/// The access keys of the tabs (RULES.md § Effects Toolbar, workfiles/20261120-effect-tab-shortcuts.md): a letter of each
/// tab's label in the UI language, unique within its toolbar — Alt + the letter selects a cell effect's tab, Alt + Shift +
/// the letter a Global tab, as a click on the tab does. The letters live in the resources beside the labels
/// (<c>MainEffectCropKey</c>), so each language has its own.
/// </summary>
internal static class TabAccessKeys
{
    /// <summary>The modifiers selecting a cell effect's tab.</summary>
    public const Keys CellModifiers = Keys.Alt;

    /// <summary>The modifiers selecting a Global tab.</summary>
    public const Keys GlobalModifiers = Keys.Alt | Keys.Shift;

    /// <summary>The access key of a cell effect's tab, an upper-case letter A to Z, in the UI language.</summary>
    public static char KeyOf(ImageEffect effect) => Letter(effect switch
    {
        ImageEffect.Background => Strings.MainEffectBackgroundKey,
        ImageEffect.Crop => Strings.MainEffectCropKey,
        ImageEffect.Cutout => Strings.MainEffectCutoutKey,
        ImageEffect.Upscale => Strings.MainEffectUpscaleKey,
        ImageEffect.Zoom => Strings.MainEffectZoomKey,
        ImageEffect.Animations => Strings.MainEffectAnimationsKey,
        ImageEffect.Rotate => Strings.MainEffectRotateKey,
        ImageEffect.Flip => Strings.MainEffectFlipKey,
        ImageEffect.Frames => Strings.MainEffectFramesKey,
        ImageEffect.Colors => Strings.MainEffectColorsKey,
        ImageEffect.Blur => Strings.MainEffectBlurKey,
        ImageEffect.Volume => Strings.MainEffectVolumeKey,
        _ => "",
    });

    /// <summary>The access key of a Global tab, an upper-case letter A to Z, in the UI language.</summary>
    public static char KeyOf(GlobalEffect effect) => Letter(effect switch
    {
        GlobalEffect.Format => Strings.MainGlobalFormatKey,
        GlobalEffect.Soundtrack => Strings.MainGlobalSoundtrackKey,
        GlobalEffect.Fade => Strings.MainGlobalFadeKey,
        GlobalEffect.Borders => Strings.MainGlobalBordersKey,
        GlobalEffect.Seams => Strings.MainGlobalSeamsKey,
        GlobalEffect.GridBackground => Strings.MainGlobalGridBackgroundKey,
        GlobalEffect.Cascade => Strings.MainGlobalCascadeKey,
        GlobalEffect.Layers => Strings.MainGlobalLayersKey,
        GlobalEffect.Surfaces => Strings.MainGlobalSurfacesKey,
        _ => "",
    });

    /// <summary>The cell effect whose tab <paramref name="keyData"/> selects — Alt + its letter, nothing else held.</summary>
    public static ImageEffect? CellEffectFor(Keys keyData) =>
        Find(keyData, CellModifiers, Enum.GetValues<ImageEffect>(), KeyOf);

    /// <summary>The Global tab <paramref name="keyData"/> selects — Alt + Shift + its letter, nothing else held.</summary>
    public static GlobalEffect? GlobalEffectFor(Keys keyData) =>
        Find(keyData, GlobalModifiers, Enum.GetValues<GlobalEffect>(), KeyOf);

    /// <summary>The shortcut as the tooltip names it: <c>Alt+C</c>, <c>Alt+Shift+D</c> — key names in English in every language.</summary>
    public static string Shortcut(char key, bool global) => (global ? "Alt+Shift+" : "Alt+") + key;

    /// <summary>
    /// Where <paramref name="key"/> is in <paramref name="label"/>, the character drawn underlined: its first occurrence,
    /// case- and accent-insensitive (<c>Rotation</c> / O → 1, <c>Détourage</c> / D → 0); -1 when the label lacks it.
    /// </summary>
    public static int UnderlineIndex(string label, char key)
    {
        char wanted = Folded(key);
        for (int i = 0; i < label.Length; i++)
        {
            if (Folded(label[i]) == wanted)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// <paramref name="label"/> with an <c>&amp;</c> before the character at <paramref name="index"/>, its own <c>&amp;</c>
    /// doubled: the text <see cref="TextRenderer"/> draws with that character underlined.
    /// </summary>
    public static string WithPrefix(string label, int index)
    {
        var text = new StringBuilder(label.Length + 2);
        for (int i = 0; i < label.Length; i++)
        {
            if (i == index)
            {
                text.Append('&');
            }

            text.Append(label[i] == '&' ? "&&" : label[i].ToString());
        }

        return text.ToString();
    }

    private static TEffect? Find<TEffect>(Keys keyData, Keys modifiers, TEffect[] effects, Func<TEffect, char> keyOf)
        where TEffect : struct, Enum
    {
        var code = keyData & Keys.KeyCode;
        if ((keyData & Keys.Modifiers) != modifiers || code is < Keys.A or > Keys.Z)
        {
            return null;
        }

        foreach (var effect in effects)
        {
            if (keyOf(effect) == (char)code)
            {
                return effect;
            }
        }

        return null;
    }

    private static char Letter(string key) => key.Length == 1 ? char.ToUpperInvariant(key[0]) : '\0';

    /// <summary>A character upper-cased, its accent removed: <c>é</c> → <c>E</c>.</summary>
    private static char Folded(char c)
    {
        var decomposed = c.ToString().Normalize(NormalizationForm.FormD);
        return char.ToUpperInvariant(decomposed[0]);
    }
}
