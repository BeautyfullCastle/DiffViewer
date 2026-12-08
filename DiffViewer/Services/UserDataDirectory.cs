using System.IO;

namespace DiffViewer.Services;

/// <summary>The settings and recent comparisons belong to the same application profile.</summary>
internal static class UserDataDirectory
{
    public static string Current =>
        Environment.GetEnvironmentVariable("DIFFVIEWER_DATA_DIR") is { Length: > 0 } directory
            ? Path.GetFullPath(directory)
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DiffViewer");
}
