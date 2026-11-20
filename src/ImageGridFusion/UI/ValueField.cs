using System.ComponentModel;
using System.Globalization;
using System.Text.RegularExpressions;
using ImageGridFusion.Resources;

namespace ImageGridFusion.UI;

/// <summary>
/// What an option slider's shown value is (RULES.md § Options Toolbar › Typed Values,
/// workfiles/20261105-slider-exact-value.md): from the slider's value to the number its caption shows, and back. The
/// bounds shown are the slider's own ends, read through it, so a range changed at run time is followed.
/// </summary>
internal sealed record SliderValue(Func<int, double> ToShown, Func<double, int> ToSlider)
{
    /// <summary>The number shown is the slider's value: a percent, a signed percent, a count.</summary>
    public static SliderValue Plain { get; } = new(value => value, shown => (int)Math.Round(shown));

    /// <summary>An angle shown in degrees, the slider's value: a value typed out of range wraps round the full turn.</summary>
    public static SliderValue Angle { get; } = Plain with { Turn = 360 };

    /// <summary>The slider's value negated: its right end the smallest number shown (the Animations cycle).</summary>
    public static SliderValue Negated { get; } = new(value => -value, shown => -(int)Math.Round(shown));

    /// <summary>
    /// The value of a full turn when the value is an angle: a number typed outside the bounds is brought back within
    /// them by whole turns rather than clamped; <c>null</c> for every other value.
    /// </summary>
    public double? Turn { get; init; }

    /// <summary>
    /// Applies the number typed exactly, in place of setting the slider — the zoom, finer than its slider's log scale;
    /// <c>null</c> to set the slider.
    /// </summary>
    public Action<double>? Exact { get; init; }

    /// <summary>The slider's value times <paramref name="step"/>: tenths of a second, Speed's quarters, the Cutout's fiftieths.</summary>
    public static SliderValue Scaled(double step) => new(value => value * step, shown => (int)Math.Round(shown / step));

    /// <summary>
    /// A zoom in percent on a slider in hundredths of a doubling, snapping to 100 % near its mark as the slider does,
    /// applied exactly by <paramref name="exact"/>, which takes the zoom as a factor.
    /// </summary>
    public static SliderValue Zoom(Action<double> exact) => new(
        value => Math.Abs(value) <= 4 ? 100 : 100 * Math.Pow(2, value / 100.0),
        shown => (int)Math.Round(Math.Log2(shown / 100) * 100))
    {
        Exact = zoom => exact(zoom / 100),
    };
}

/// <summary>
/// The field typing an option slider's value (RULES.md § Options Toolbar › Typed Values,
/// workfiles/20261105-slider-exact-value.md): a click on the slider's caption, or F2 or Enter on the slider, lays a text
/// box over the caption's value (<see cref="SliderCaption.ValueBounds"/>); the number is typed in the unit shown, Enter
/// or a click elsewhere applies it through the slider and closes the field, Escape closes it as it was. One field open
/// at a time, for the whole app.
/// </summary>
internal static class ValueField
{
    // The number of a caption's value, its sign included: "+45" in "+45°", "1.5" in "×1.5", "0,5" in "0,5 s".
    private static readonly Regex NumberPattern = new(@"[+\-−]?(\d+([.,]\d*)?|[.,]\d+)", RegexOptions.CultureInvariant);

    private const TextFormatFlags Flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;

    private static readonly ToolTip Tips = new();
    private static ValueBox? open;

    /// <summary>Whether a slider's value field holds the focus: it keeps the editing keys (RULES.md § Undo History).</summary>
    public static bool IsEditing => open is { Focused: true };

    /// <summary>
    /// Makes <paramref name="caption"/> open the field typing <paramref name="slider"/>'s value — a click on it, F2 or
    /// Enter on the slider — its cursor an I-beam and its tooltip giving the bounds.
    /// </summary>
    public static void Attach(SliderCaption caption, TrackBar slider, SliderValue value)
    {
        caption.Cursor = Cursors.IBeam;
        caption.MouseEnter += (_, _) => Tips.SetToolTip(caption, TipOf(caption, slider, value));
        caption.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                Open(caption, slider, value);
            }
        };
        slider.KeyDown += (_, e) =>
        {
            if (e.KeyCode is Keys.F2 or Keys.Enter && e.Modifiers == Keys.None)
            {
                e.Handled = e.SuppressKeyPress = true;
                Open(caption, slider, value);
            }
        };
        caption.VisibleChanged += (_, _) =>
        {
            // Its options hidden — another tab, by a click or Alt + letter — the field applies and closes first.
            if (!caption.Visible && open?.Caption == caption)
            {
                Close(apply: true, focusSlider: false);
            }
        };
        caption.EnabledChanged += (_, _) =>
        {
            // Disabled — the option no longer applies, or an export locks the toolbars — nothing is applied.
            if (!caption.Enabled && open?.Caption == caption)
            {
                Close(apply: false, focusSlider: false);
            }
        };
    }

    /// <summary>The number typed, read leniently: a decimal point or comma, the unit and spaces around it; <c>null</c> when none.</summary>
    public static double? Parse(string text)
    {
        string compact = string.Concat(text.Where(c => !char.IsWhiteSpace(c)));
        var match = NumberPattern.Match(compact);
        if (!match.Success
            || compact[..match.Index].Any(char.IsDigit)
            || compact[(match.Index + match.Length)..].Any(char.IsDigit))
        {
            return null;
        }

        string number = match.Value.Replace('−', '-').Replace(',', '.');
        return double.TryParse(number, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double parsed)
            ? parsed
            : null;
    }

    /// <summary>
    /// The value a number typed gives, within the slider's bounds shown: an angle out of them wrapped round its turn,
    /// any other value clamped.
    /// </summary>
    public static double Bounded(double typed, double low, double high, double? turn)
    {
        if (turn is { } full && (typed < low || typed > high))
        {
            typed = low + (((typed - low) % full) + full) % full;
        }

        return Math.Clamp(typed, low, high);
    }

    private static (double Low, double High) BoundsOf(TrackBar slider, SliderValue value)
    {
        double a = value.ToShown(slider.Minimum);
        double b = value.ToShown(slider.Maximum);
        return (Math.Min(a, b), Math.Max(a, b));
    }

    // The value's number as the caption shows it, with what stands before and after it.
    private static (string Before, Match Number, string After)? NumberIn(SliderCaption caption)
    {
        string value = caption.Parts.Value;
        var match = NumberPattern.Match(value);
        return match.Success ? (value[..match.Index], match, value[(match.Index + match.Length)..]) : null;
    }

    private static int DecimalsOf(string number)
    {
        int separator = number.IndexOfAny(['.', ',']);
        return separator < 0 ? 0 : number.Length - separator - 1;
    }

    // A bound written as the caption writes its number: its decimals, its explicit sign.
    private static string BoundText(double bound, string shown)
    {
        string digits = new('0', DecimalsOf(shown));
        string format = digits.Length == 0 ? "0" : "0." + digits;
        return shown.StartsWith('+') || shown.StartsWith('-') || shown.StartsWith('−')
            ? Texts.Number(bound, $"+{format};-{format};{format}")
            : Texts.Number(bound, format);
    }

    private static string TipOf(SliderCaption caption, TrackBar slider, SliderValue value)
    {
        if (NumberIn(caption) is not { } found)
        {
            return "";
        }

        var (before, number, after) = found;
        var (low, high) = BoundsOf(slider, value);
        return Texts.Format(
            Strings.ValueFieldTip,
            before + BoundText(low, number.Value),
            before + BoundText(high, number.Value) + after.TrimEnd());
    }

    private static void Open(SliderCaption caption, TrackBar slider, SliderValue value)
    {
        if (!caption.Enabled || !slider.Enabled || !caption.Visible || caption.FindForm() is not { } form || NumberIn(caption) is not { } found)
        {
            return;
        }

        var (before, number, _) = found;

        Close(apply: true, focusSlider: false);
        var (low, high) = BoundsOf(slider, value);
        var bounds = caption.ValueBounds;
        int Measure(string text) => TextRenderer.MeasureText(text, caption.Font, Size.Empty, Flags).Width;

        // As wide as the widest number of the range, a few pixels for the caret and the border.
        int width = new[] { number.Value, BoundText(low, number.Value), BoundText(high, number.Value) }.Max(Measure) + caption.LogicalToDeviceUnits(10);
        int height = caption.Font.Height + caption.LogicalToDeviceUnits(4);
        int numberLeft = bounds.X + Measure(before);

        // Above the slider the value stands at the caption's right: the field grows leftwards, over the space before it.
        int left = caption.Above ? numberLeft + Measure(number.Value) - width + caption.LogicalToDeviceUnits(3) : numberLeft - caption.LogicalToDeviceUnits(3);
        int top = bounds.Y + (bounds.Height - height) / 2;
        var at = form.PointToClient(caption.PointToScreen(new Point(left, top)));

        var box = new ValueBox(caption, slider, value, low, high, number.Value)
        {
            Font = caption.Font,
            Text = number.Value,
            Bounds = new Rectangle(at, new Size(width, height)),
        };
        open = box;
        form.Controls.Add(box);
        box.BringToFront();
        box.Focus();
        box.SelectAll();
    }

    private static void Close(bool apply, bool focusSlider)
    {
        if (open is not { } box || box.Closing)
        {
            return;
        }

        box.Closing = true;
        open = null;
        Application.RemoveMessageFilter(box);
        if (apply && box.Modified)
        {
            Apply(box);
        }

        if (focusSlider && box.Slider.CanFocus)
        {
            box.Slider.Focus();
        }

        box.Parent?.Controls.Remove(box);
        box.Dispose();
    }

    // The number typed applied through the slider's own route — or exactly, the zoom — so the effect turns on and the
    // undo history takes one step; a value not a number, or the value shown, applies nothing.
    private static void Apply(ValueBox box)
    {
        if (Parse(box.Text) is not { } typed)
        {
            return;
        }

        double wanted = Bounded(typed, box.Low, box.High, box.Value.Turn);
        if (Parse(box.Shown) is { } shown && Math.Abs(wanted - shown) < 0.5 * Math.Pow(10, -DecimalsOf(box.Shown)))
        {
            return;
        }

        if (box.Value.Exact is { } exact)
        {
            exact(wanted);
            return;
        }

        int target = Math.Clamp(box.Value.ToSlider(wanted), box.Slider.Minimum, box.Slider.Maximum);
        if (target != box.Slider.Value)
        {
            box.Slider.Value = target;
        }
    }

    /// <summary>
    /// The text box of an open field. It watches the app's mouse presses while open, so a click anywhere else applies
    /// the value before that click does anything — selecting another cell included.
    /// </summary>
    private sealed class ValueBox : TextBox, IMessageFilter
    {
        private const int WmLButtonDown = 0x0201;
        private const int WmRButtonDown = 0x0204;
        private const int WmMButtonDown = 0x0207;
        private const int WmNcLButtonDown = 0x00A1;
        private const int WmNcRButtonDown = 0x00A4;

        public ValueBox(SliderCaption caption, TrackBar slider, SliderValue value, double low, double high, string shown)
        {
            this.Caption = caption;
            this.Slider = slider;
            this.Value = value;
            this.Low = low;
            this.High = high;
            this.Shown = shown;
            this.AutoSize = false;
            this.BorderStyle = BorderStyle.FixedSingle;
            this.TextAlign = HorizontalAlignment.Right;
            Application.AddMessageFilter(this);
        }

        public SliderCaption Caption { get; }

        public TrackBar Slider { get; }

        public SliderValue Value { get; }

        public double Low { get; }

        public double High { get; }

        /// <summary>The number the caption showed when the field opened.</summary>
        public string Shown { get; }

        /// <summary>Set once the field closes, so a close it causes — its Leave — closes nothing twice.</summary>
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool Closing { get; set; }

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg is WmLButtonDown or WmRButtonDown or WmMButtonDown or WmNcLButtonDown or WmNcRButtonDown
                && m.HWnd != this.Handle)
            {
                Close(apply: true, focusSlider: false);
            }

            return false;
        }

        protected override bool IsInputKey(Keys keyData) =>
            keyData is Keys.Enter or Keys.Escape || base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            switch (e.KeyData)
            {
                case Keys.Enter:
                    e.Handled = e.SuppressKeyPress = true;
                    Close(apply: true, focusSlider: true);
                    return;
                case Keys.Escape:
                    e.Handled = e.SuppressKeyPress = true;
                    Close(apply: false, focusSlider: true);
                    return;
                case Keys.Up or Keys.Down:
                    // The field is for typing; the slider beside it steps (workfiles/20261105-slider-exact-value.md Iteration 3).
                    e.Handled = true;
                    return;
            }

            base.OnKeyDown(e);
        }

        // The wheel changes nothing over the field, nor scrolls what lies under it.
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (e is HandledMouseEventArgs handled)
            {
                handled.Handled = true;
            }
        }

        // Left by the keyboard (Tab…): applied once the focus has moved, never while it moves. A click elsewhere was
        // applied before it, by the message filter, and Enter or Escape closed the field already.
        protected override void OnLeave(EventArgs e)
        {
            base.OnLeave(e);
            if (!this.Closing)
            {
                this.BeginInvoke(() => Close(apply: true, focusSlider: false));
            }
        }
    }
}
