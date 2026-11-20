using ImageGridFusion.Composition;

namespace ImageGridFusion.Tests.Composition;

/// <summary>The All surfaces checkbox after the surface count changes (workfiles/20261120-surface-cascade-full-preview.md § The Checkbox).</summary>
[TestClass]
public sealed class SurfaceSequenceTests
{
    [TestMethod]
    public void ASecondSurfaceChecksIt()
    {
        Assert.IsTrue(SurfaceSequence.AfterCount(sequence: false, before: 1, after: 2));
    }

    [TestMethod]
    public void EveryPassageFromOneToTwoChecksItAgain()
    {
        bool sequence = SurfaceSequence.AfterCount(sequence: true, before: 2, after: 1);
        Assert.IsFalse(sequence);

        Assert.IsTrue(SurfaceSequence.AfterCount(sequence, before: 1, after: 2));
    }

    [TestMethod]
    public void TheUsersUncheckIsKeptWhileThereAreTwoOrMore()
    {
        Assert.IsFalse(SurfaceSequence.AfterCount(sequence: false, before: 2, after: 3));
        Assert.IsFalse(SurfaceSequence.AfterCount(sequence: false, before: 3, after: 2));
    }

    [TestMethod]
    public void TheUsersCheckIsKeptWhileThereAreTwoOrMore()
    {
        Assert.IsTrue(SurfaceSequence.AfterCount(sequence: true, before: 3, after: 4));
        Assert.IsTrue(SurfaceSequence.AfterCount(sequence: true, before: 3, after: 2));
    }

    [TestMethod]
    public void BackAtOneSurfaceItIsUnchecked()
    {
        Assert.IsFalse(SurfaceSequence.AfterCount(sequence: true, before: 2, after: 1));
    }

    [TestMethod]
    public void AnUndoAddingSeveralSurfacesAtOnceChecksIt()
    {
        Assert.IsTrue(SurfaceSequence.AfterCount(sequence: false, before: 1, after: 3));
    }
}
