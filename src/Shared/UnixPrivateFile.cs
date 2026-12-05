using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace TqkLibrary.Proxy.Internal
{
    // Shared source: linked into TqkLibrary.Proxy.SshCli and TqkLibrary.Proxy.Vpn.WireProxyCli via
    // <Compile Include="..\Shared\UnixPrivateFile.cs" Link=...>, so each package compiles its own
    // internal copy without adding public API to TqkLibrary.Proxy.
    /// <summary>
    /// Creates a new file on Linux/macOS that is 0600 from the moment it exists, so a secret
    /// written into it is never readable by other users, not even for an instant.
    /// </summary>
    internal static class UnixPrivateFile
    {
        public static void Write(string path, string content)
        {
            byte[] bytes = new UTF8Encoding(false).GetBytes(content);
#if NET7_0_OR_GREATER
            if (OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Unix file modes do not apply on Windows.");
            var options = new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None,
                UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
            };
            using (var stream = new FileStream(path, options))
                stream.Write(bytes, 0, bytes.Length);
#else
            using (FileStream stream = OpenWithLibc(path) ?? CreateEmptyThenChmod(path))
                stream.Write(bytes, 0, bytes.Length);
#endif
        }

#if !NET7_0_OR_GREATER
        [DllImport("libc", EntryPoint = "open", SetLastError = true)]
        static extern int LibcOpen(byte[] path, int flags, int mode);

        // open(2) with O_CREAT|O_EXCL and mode 0600 creates the file atomically with those bits.
        static FileStream? OpenWithLibc(string path)
        {
            const int O_WRONLY = 0x1;
            bool isMac = RuntimeInformation.IsOSPlatform(OSPlatform.OSX);
            int O_CREAT = isMac ? 0x200 : 0x40;
            int O_EXCL = isMac ? 0x800 : 0x80;
            int fd;
            byte[] nativePath = Encoding.UTF8.GetBytes(path + "\0");
            try { fd = LibcOpen(nativePath, O_WRONLY | O_CREAT | O_EXCL, 0x180 /* 0600 */); }
            catch (DllNotFoundException) { return null; }
            catch (EntryPointNotFoundException) { return null; }
            if (fd < 0)
                throw new IOException($"Could not create private file '{path}' (errno {Marshal.GetLastWin32Error()}).");
            var handle = new SafeFileHandle((IntPtr)fd, true);
            // open(2) is variadic: on Apple arm64 the mode argument is read from the stack, but this
            // non-variadic P/Invoke passes it in a register, so the created mode is garbage there.
            // Force 0600 with fchmod (not variadic) while the file is still empty, before any write.
            if (LibcFchmod(fd, 0x180) != 0)
            {
                int errno = Marshal.GetLastWin32Error();
                handle.Dispose();
                try { File.Delete(path); } catch { }
                throw new IOException($"fchmod 0600 failed for '{path}' (errno {errno}).");
            }
            return new FileStream(handle, FileAccess.Write);
        }

        [DllImport("libc", EntryPoint = "fchmod", SetLastError = true)]
        static extern int LibcFchmod(int fd, uint mode);

        // Last resort when libc cannot be called: narrow the file while it is still empty, and fail
        // rather than go on writing the secret into a file other users may read.
        static FileStream CreateEmptyThenChmod(string path)
        {
            var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                var psi = new ProcessStartInfo("chmod") { UseShellExecute = false, CreateNoWindow = true };
#if NET6_0_OR_GREATER
                psi.ArgumentList.Add("600");
                psi.ArgumentList.Add("--");
                psi.ArgumentList.Add(path);
#else
                psi.Arguments = "600 -- \"" + path.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
#endif
                using var chmod = Process.Start(psi) ?? throw new IOException("chmod could not be started");
                if (!chmod.WaitForExit(5000) || chmod.ExitCode != 0)
                    throw new IOException($"chmod 600 failed for '{path}'");
                return stream;
            }
            catch
            {
                stream.Dispose();
                try { File.Delete(path); } catch { }
                throw;
            }
        }
#endif
    }
}
