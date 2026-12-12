using System.Text.Json;

namespace HoverPocket.Shell.Configuration;

internal static class RecoverableJsonFile
{
    public static void Write<T>(string path, T value, JsonSerializerOptions options, ref bool preservePrevious, bool overwrite = true)
    {
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, value, options);
                stream.Flush(flushToDisk: true);
            }

            if (preservePrevious)
            {
                File.Replace(temporary, path, $"{path}.{Guid.NewGuid():N}.recovery");
                preservePrevious = false;
            }
            else
            {
                File.Move(temporary, path, overwrite);
            }
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
