namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Watching;

/// <summary>Takes all permissions from a file or folder until disposed; skips the test where the platform does not enforce them.</summary>
internal sealed class Permissions : IDisposable
{
    private readonly string _path;
    private readonly UnixFileMode _mode;

    private Permissions(string path)
    {
        _path = path;
        if (!OperatingSystem.IsWindows())
        {
            _mode = File.GetUnixFileMode(path);
            File.SetUnixFileMode(path, UnixFileMode.None);
        }
    }

    public static Permissions Deny(string path)
    {
        if (OperatingSystem.IsWindows() || Environment.IsPrivilegedProcess)
        {
            Skip.Test("The platform does not enforce file permissions for this user.");
        }

        return new Permissions(path);
    }

    public void Dispose()
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(_path, _mode);
        }
    }
}
