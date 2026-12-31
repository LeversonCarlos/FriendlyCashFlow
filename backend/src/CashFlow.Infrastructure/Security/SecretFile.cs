using System.Security.Cryptography;

namespace CashFlow.Infrastructure.Security;

internal static class SecretFile
{
   private const int Bytes = 48;

   public static string ReadOrCreate(string path)
   {
      path = Path.GetFullPath(path);
      if (!File.Exists(path)) Create(path);
      return File.ReadAllText(path).Trim();
   }

   private static void Create(string path)
   {
      Directory.CreateDirectory(Path.GetDirectoryName(path)!);
      try
      {
         // CreateNew: of two processes starting together, only one writes.
         using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
         if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
         using var writer = new StreamWriter(file);
         writer.Write(Convert.ToBase64String(RandomNumberGenerator.GetBytes(Bytes)));
      }
      catch (IOException) when (File.Exists(path))
      {
      }
   }
}
