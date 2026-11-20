namespace ImageGridFusion.Composition;

/// <summary>
/// The tabs of the Global toolbar, in their order (see RULES.md): the <see cref="Format"/>, a global
/// setting always in force, then the effects of the whole grid.
/// </summary>
public enum GlobalEffect
{
    Format,
    Soundtrack,
    Fade,
    Borders,
    Seams,
    GridBackground,
    Cascade,
    Layers,

    /// <summary>The surface cascade: the surfaces played one after the other (workfiles/20261106-surface-cascade.md).</summary>
    Surfaces,
}
