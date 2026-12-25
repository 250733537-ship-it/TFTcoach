using System.Reflection;

// Let Windows negotiate HTTPS using its current TLS defaults, even with the legacy csc.exe.
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly: AssemblyVersion(AppVersion.Number)]
[assembly: AssemblyFileVersion(AppVersion.Number + ".0")]

internal static class AppVersion {
    internal const string Number = "3.7.0";
}
