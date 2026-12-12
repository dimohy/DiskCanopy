namespace DiskCanopy;

internal static class AppIcon
{
    public static readonly ReadOnlyMemory<byte> Data = Read();

    private static byte[] Read()
    {
        using var source = typeof(AppIcon).Assembly.GetManifestResourceStream("DiskCanopy.ico")
            ?? throw new InvalidOperationException("The application icon was not embedded.");
        var data = new byte[source.Length];
        source.ReadExactly(data);
        return data;
    }
}
