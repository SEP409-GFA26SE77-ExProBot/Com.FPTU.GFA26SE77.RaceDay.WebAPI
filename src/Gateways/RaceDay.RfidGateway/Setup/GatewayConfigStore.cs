using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RaceDay.RfidGateway.Setup;

public static class GatewayConfigStore
{
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static void Save(string path, JsonObject document)
    {
        var json = document.ToJsonString(WriteOptions) + Environment.NewLine;
        SaveAtomic(path, json);
    }

    /// <summary>
    /// Tạo file mới. Bước ghi cuối không ghi đè nếu đích vừa xuất hiện.
    /// </summary>
    public static void CreateExclusive(string path, JsonObject document)
    {
        var json = document.ToJsonString(WriteOptions) + Environment.NewLine;
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath);
        if (string.IsNullOrEmpty(directory))
        {
            throw new IOException($"Đường dẫn cấu hình không hợp lệ: {path}");
        }

        Directory.CreateDirectory(directory);
        var temp = Path.Combine(directory, $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temp, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(temp, fullPath);
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    public static Exception? TrySave(string path, JsonObject document)
    {
        try
        {
            Save(path, document);
            return null;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return ex;
        }
    }

    public static Exception? ProbeWritable(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath);
        if (string.IsNullOrEmpty(directory))
        {
            return new IOException($"Đường dẫn cấu hình không hợp lệ: {path}");
        }

        var probe = Path.Combine(directory, $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.probe");
        try
        {
            if (File.Exists(fullPath) && (File.GetAttributes(fullPath) & FileAttributes.ReadOnly) != 0)
            {
                throw new UnauthorizedAccessException($"Không ghi được cấu hình vào '{fullPath}'.");
            }

            Directory.CreateDirectory(directory);
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
            }

            return null;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return ex;
        }
        finally
        {
            TryDelete(probe);
        }
    }

    public static void SaveAtomic(string path, string contents)
    {
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath);
        if (string.IsNullOrEmpty(directory))
        {
            throw new IOException($"Đường dẫn cấu hình không hợp lệ: {path}");
        }

        if (File.Exists(fullPath) && (File.GetAttributes(fullPath) & FileAttributes.ReadOnly) != 0)
        {
            throw new UnauthorizedAccessException($"Không ghi được cấu hình vào '{fullPath}'.");
        }

        Directory.CreateDirectory(directory);
        var temp = Path.Combine(directory, $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temp, contents, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            if (File.Exists(fullPath))
            {
                File.Replace(temp, fullPath, destinationBackupFileName: null, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(temp, fullPath);
            }
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    public static string SuggestedPath(string fileName)
    {
        var safeName = string.IsNullOrWhiteSpace(fileName) ? "gateway.json" : Path.GetFileName(fileName);
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "RaceDay",
            "RfidGateway",
            safeName);
    }

    public static string DescribeNotWritable(string path)
    {
        return string.Join(Environment.NewLine,
        [
            $"Không ghi được cấu hình vào '{path}'.",
            "Hãy lưu tại một thư mục mà tài khoản này ghi được, ví dụ:",
            SuggestedPath(Path.GetFileName(path))
        ]);
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
