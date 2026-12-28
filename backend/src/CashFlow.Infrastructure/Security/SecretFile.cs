using System.Security.Cryptography;

namespace CashFlow.Infrastructure.Security;

/// <summary>
/// A secret an installation makes for itself the first time it starts and keeps in a file from then on,
/// so that nobody has to invent one and none ships with the application.
/// </summary>
internal static class SecretFile
{
   private const int Bytes = 48;

   /// <summary>Reads the secret in the file, writing a random one there first when the file does not exist.</summary>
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
         // CreateNew: of two processes starting together, one writes and the other reads what was written.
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
