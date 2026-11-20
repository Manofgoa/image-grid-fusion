using ImageGridFusion.Composition;

namespace ImageGridFusion.Tests.Composition;

/// <summary>The All surfaces checkbox after the surface count changes (workfiles/20261120-surface-cascade-full-preview.md § The Checkbox).</summary>
[TestClass]
public sealed class SurfacePreviewTests
{
    [TestMethod]
    public void ASecondSurfaceChecksIt()
    {
        Assert.IsTrue(SurfacePreview.AfterCount(sequence: false, before: 1, after: 2));
    }

    [TestMethod]
    public void EveryPassageFromOneToTwoChecksItAgain()
    {
        bool sequence = SurfacePreview.AfterCount(sequence: true, before: 2, after: 1);
        Assert.IsFalse(sequence);

        Assert.IsTrue(SurfacePreview.AfterCount(sequence, before: 1, after: 2));
    }

    [TestMethod]
    public void TheUsersUncheckIsKeptWhileThereAreTwoOrMore()
    {
        Assert.IsFalse(SurfacePreview.AfterCount(sequence: false, before: 2, after: 3));
        Assert.IsFalse(SurfacePreview.AfterCount(sequence: false, before: 3, after: 2));
    }

    [TestMethod]
    public void TheUsersCheckIsKeptWhileThereAreTwoOrMore()
    {
        Assert.IsTrue(SurfacePreview.AfterCount(sequence: true, before: 3, after: 4));
        Assert.IsTrue(SurfacePreview.AfterCount(sequence: true, before: 3, after: 2));
    }

    [TestMethod]
    public void BackAtOneSurfaceItIsUnchecked()
    {
        Assert.IsFalse(SurfacePreview.AfterCount(sequence: true, before: 2, after: 1));
    }

    [TestMethod]
    public void AnUndoAddingSeveralSurfacesAtOnceChecksIt()
    {
        Assert.IsTrue(SurfacePreview.AfterCount(sequence: false, before: 1, after: 3));
    }
}
