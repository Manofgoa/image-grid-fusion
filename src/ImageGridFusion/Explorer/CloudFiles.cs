namespace ImageGridFusion.Explorer;

/// <summary>
/// A sync client's placeholder — OneDrive, Dropbox, Google Drive in its folder mode (the Cloud Files API): a
/// file shown on the disk but not downloaded, which reading its content makes Windows download. Told by its
/// attributes alone, never by opening it. A provider that flags none of them is not recognised. See
/// workfiles/20261105-cloud-placeholders.md § Detection.
/// </summary>
internal static class CloudFiles
{
    /// <summary><c>FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS</c>: reading the content downloads it.</summary>
    public const FileAttributes RecallOnDataAccess = (FileAttributes)0x400000;

    /// <summary><c>FILE_ATTRIBUTE_RECALL_ON_OPEN</c>: opening the file downloads it.</summary>
    public const FileAttributes RecallOnOpen = (FileAttributes)0x40000;

    /// <summary>☁, the cloud file's emoji: its tile's badge and its tooltip line.</summary>
    public const string Glyph = "☁️";

    private const FileAttributes Placeholder = RecallOnDataAccess | RecallOnOpen | FileAttributes.Offline;

    /// <summary>Whether a file with these attributes is a placeholder, its content not on this device.</summary>
    public static bool IsPlaceholder(FileAttributes attributes) => (attributes & Placeholder) != 0;

    /// <summary>Whether the file at <paramref name="path"/> is a placeholder now; false when its attributes cannot be read.</summary>
    public static bool IsPlaceholder(string path)
    {
        try
        {
            return IsPlaceholder(File.GetAttributes(path));
        }
        catch (Exception ex) when (FileIndex.IsFileError(ex) || ex is ArgumentException or NotSupportedException)
        {
            return false;
        }
    }
}
