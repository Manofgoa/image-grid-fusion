using System.Numerics.Tensors;
using System.Runtime.CompilerServices;

namespace ImageGridFusion.Explorer;

/// <summary>
/// An image's embedding as <see cref="VisionIndex"/> keeps it: <see cref="Half"/> values in a block shared with other
/// images, half the weight of <see cref="float"/> and no object of its own (workfiles/20261120-exe-size-and-memory.md
/// § Embeddings in Memory). Its scores are computed in <see cref="float"/>, the values converted on the fly; its spread
/// over the vocabulary's concepts is kept with it, computed once.
/// </summary>
internal readonly struct ImageEmbedding
{
    private readonly Half[] _block;
    private readonly int _offset;
    private readonly StrongBox<object?> _spread;

    internal ImageEmbedding(Half[] block, int offset, int length, StrongBox<object?> spread)
    {
        this._block = block;
        this._offset = offset;
        this.Length = length;
        this._spread = spread;
    }

    /// <summary>How many values it holds.</summary>
    public int Length { get; }

    /// <summary>Its values, as stored.</summary>
    public ReadOnlySpan<Half> Values => new(this._block, this._offset, this.Length);

    /// <summary>Its values in <see cref="float"/>, a new array.</summary>
    public float[] ToArray()
    {
        var values = new float[this.Length];
        TensorPrimitives.ConvertToSingle(this.Values, values);
        return values;
    }

    /// <summary>The dot product with <paramref name="other"/>: the cosine similarity of two embeddings of length 1.</summary>
    public float Dot(ReadOnlySpan<float> other)
    {
        Span<float> values = this.Length <= 1024 ? stackalloc float[this.Length] : new float[this.Length];
        TensorPrimitives.ConvertToSingle(this.Values, values);
        return Embeddings.Dot(values, other);
    }

    /// <summary>Its spread over <paramref name="concepts"/>, computed the first time and kept with it.</summary>
    public VisionSimilarity.Spread SpreadOver(IReadOnlyList<float[]> concepts)
    {
        // Boxed: a reference is written whole, read from the UI thread and the concepts' worker alike.
        if (Volatile.Read(ref this._spread.Value) is VisionSimilarity.Spread kept)
        {
            return kept;
        }

        var spread = VisionSimilarity.SpreadOf(this.ToArray(), concepts);
        Volatile.Write(ref this._spread.Value, spread);
        return spread;
    }
}
