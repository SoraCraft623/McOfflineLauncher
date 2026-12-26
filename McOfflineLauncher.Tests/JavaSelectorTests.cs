using McOfflineLauncher.Models;
using McOfflineLauncher.Services;
using Xunit;

namespace McOfflineLauncher.Tests;

public sealed class JavaSelectorTests
{
    private static JavaInfo MakeJava(int major, string version, string path, bool is64Bit = true, bool isArm64 = false) => new()
    {
        MajorVersion = major,
        VersionString = version,
        JavaExePath = path,
        Is64Bit = is64Bit || isArm64,
        IsArm64 = isArm64,
        Architecture = isArm64 ? "64位 (ARM64)" : (is64Bit ? "64位" : "32位")
    };

    [Fact]
    public void SelectBest_PrefersExact64BitMatch_AndPrefersJdkOverNestedJre()
    {
        var javas = new List<JavaInfo>
        {
            MakeJava(25, "25.0.5", @"C:\Java\jdk-25\bin\java.exe"),
            MakeJava(21, "21.0.13", @"C:\Java\jdk-21\bin\java.exe"),
            MakeJava(8, "1.8.0_512", @"C:\Java\jdk-8\jre\bin\java.exe"),
            MakeJava(8, "1.8.0_512", @"C:\Java\jdk-8\bin\java.exe"),
            MakeJava(17, "17.0.21", @"C:\Java\jdk-17-x86\bin\java.exe", is64Bit: false)
        };

        Assert.Equal(@"C:\Java\jdk-25\bin\java.exe", JavaSelector.SelectBest(javas, 25)?.JavaExePath);
        Assert.Equal(@"C:\Java\jdk-21\bin\java.exe", JavaSelector.SelectBest(javas, 21)?.JavaExePath);
        Assert.Equal(@"C:\Java\jdk-8\bin\java.exe", JavaSelector.SelectBest(javas, 8)?.JavaExePath);
        // For Java 17, only 32-bit Java 17 exists -> prefers closest higher 64-bit (Java 21)
        Assert.Equal(@"C:\Java\jdk-21\bin\java.exe", JavaSelector.SelectBest(javas, 17)?.JavaExePath);
    }

    [Fact]
    public void SelectBest_WhenRequiredIsHigherThanAllInstalled_PicksHighest64Bit()
    {
        var javas = new List<JavaInfo>
        {
            MakeJava(8, "1.8.0", @"C:\Java\jdk-8\bin\java.exe"),
            MakeJava(17, "17.0.21", @"C:\Java\jdk-17\bin\java.exe")
        };

        Assert.Equal(17, JavaSelector.SelectBest(javas, 21)?.MajorVersion);
    }

    [Fact]
    public void SelectBest_EmptyList_ReturnsNull()
    {
        Assert.Null(JavaSelector.SelectBest([], 21));
    }

    [Theory]
    [InlineData(7, 8)]
    [InlineData(8, 8)]
    [InlineData(9, 11)]
    [InlineData(11, 11)]
    [InlineData(16, 17)]
    [InlineData(17, 17)]
    [InlineData(18, 21)]
    [InlineData(21, 21)]
    [InlineData(22, 25)]
    [InlineData(25, 25)]
    [InlineData(26, 25)]
    public void GetRecommendedLtsMajor_MapsStrictlyToSupportedLtsTiers(int required, int expectedLts)
    {
        Assert.Equal(expectedLts, JavaSelector.GetRecommendedLtsMajor(required));
        Assert.Contains(expectedLts, JavaSelector.SupportedLtsMajors);
    }

    [Fact]
    public void EvaluateCompatibility_CompatibleNewerDoesNotPrompt_GapTooLargeAsks_MissingOffersInstall()
    {
        var only21 = new List<JavaInfo> { MakeJava(21, "21.0.13", @"C:\Java\jdk-21\bin\java.exe") };
        var only25 = new List<JavaInfo> { MakeJava(25, "25.0.5", @"C:\Java\jdk-25\bin\java.exe") };
        var only17 = new List<JavaInfo> { MakeJava(17, "17.0.21", @"C:\Java\jdk-17\bin\java.exe") };

        // Java 21 for MC needing Java 17 -> gap is 4 (<=4) -> Compatible (no install needed)
        var c1 = JavaSelector.EvaluateCompatibility(only21, 17, isArm64Os: false);
        Assert.Equal(JavaCompatibilityStatus.Compatible, c1.Status);

        // Java 25 for MC needing Java 21 -> gap is 4 (<=4) -> Compatible (no install needed)
        var c2 = JavaSelector.EvaluateCompatibility(only25, 21, isArm64Os: false);
        Assert.Equal(JavaCompatibilityStatus.Compatible, c2.Status);

        // Java 21 for MC needing Java 8 -> breaking jump -> GapTooLarge (ask whether to install Java 8)
        var g1 = JavaSelector.EvaluateCompatibility(only21, 8, isArm64Os: false);
        Assert.Equal(JavaCompatibilityStatus.GapTooLarge, g1.Status);
        Assert.Equal(8, g1.RecommendedLtsMajor);

        // Java 25 for MC needing Java 17 -> gap is 8 (>4) -> GapTooLarge (ask whether to install Java 17)
        var g2 = JavaSelector.EvaluateCompatibility(only25, 17, isArm64Os: false);
        Assert.Equal(JavaCompatibilityStatus.GapTooLarge, g2.Status);
        Assert.Equal(17, g2.RecommendedLtsMajor);

        // Only Java 17 for MC needing Java 21 -> MissingOrTooLow (offer install Java 21)
        var m1 = JavaSelector.EvaluateCompatibility(only17, 21, isArm64Os: false);
        Assert.Equal(JavaCompatibilityStatus.MissingOrTooLow, m1.Status);
        Assert.Equal(21, m1.RecommendedLtsMajor);

        // Empty list for MC needing Java 25 -> MissingOrTooLow (offer install Java 25)
        var m2 = JavaSelector.EvaluateCompatibility([], 25, isArm64Os: false);
        Assert.Equal(JavaCompatibilityStatus.MissingOrTooLow, m2.Status);
        Assert.Equal(25, m2.RecommendedLtsMajor);
    }

    [Fact]
    public void SelectBest_RespectsArm64AndX64HostArchitecture()
    {
        var javas = new List<JavaInfo>
        {
            MakeJava(21, "21.0.13", @"C:\Java\jdk-21-x64\bin\java.exe", is64Bit: true, isArm64: false),
            MakeJava(21, "21.0.13", @"C:\Java\jdk-21-arm64\bin\java.exe", is64Bit: true, isArm64: true),
            MakeJava(8, "1.8.0_512", @"C:\Java\jdk-8-x64\bin\java.exe", is64Bit: true, isArm64: false)
        };

        // On Windows ARM64: prefers native ARM64 Java 21, and falls back to x64 Java 8 when no ARM64 Java 8 exists
        Assert.Equal(@"C:\Java\jdk-21-arm64\bin\java.exe", JavaSelector.SelectBest(javas, 21, isArm64Os: true)?.JavaExePath);
        Assert.Equal(@"C:\Java\jdk-8-x64\bin\java.exe", JavaSelector.SelectBest(javas, 8, isArm64Os: true)?.JavaExePath);

        // On Windows x64: never picks ARM64 Java
        Assert.Equal(@"C:\Java\jdk-21-x64\bin\java.exe", JavaSelector.SelectBest(javas, 21, isArm64Os: false)?.JavaExePath);
    }

    [Fact]
    public void JavaScanner_ReadPeMachineArch_DetectsArm64X64AndX86EvenWhenVersionTextOmitsArch()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"mc_pe_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            static string WriteFakePe(string dir, string name, ushort machine)
            {
                string path = Path.Combine(dir, name);
                byte[] buf = new byte[0x90];
                buf[0] = (byte)'M';
                buf[1] = (byte)'Z';
                BitConverter.TryWriteBytes(buf.AsSpan(0x3C, 4), 0x80);
                buf[0x80] = (byte)'P';
                buf[0x81] = (byte)'E';
                BitConverter.TryWriteBytes(buf.AsSpan(0x84, 2), machine);
                File.WriteAllBytes(path, buf);
                return path;
            }

            string armExe = WriteFakePe(tempDir, "java_arm64.exe", 0xAA64);
            string x64Exe = WriteFakePe(tempDir, "java_x64.exe", 0x8664);
            string x86Exe = WriteFakePe(tempDir, "java_x86.exe", 0x014C);

            var armPe = JavaScanner.ReadPeMachineArch(armExe);
            var x64Pe = JavaScanner.ReadPeMachineArch(x64Exe);
            var x86Pe = JavaScanner.ReadPeMachineArch(x86Exe);

            Assert.Equal(JavaScanner.PeMachineArch.Arm64, armPe);
            Assert.Equal(JavaScanner.PeMachineArch.X64, x64Pe);
            Assert.Equal(JavaScanner.PeMachineArch.X86, x86Pe);

            // Real Temurin ARM64 `java -version` output omits "aarch64"/"arm64" and only prints "64-Bit Server VM"
            const string temurinOutput = """
                openjdk version "21.0.5" 2024-10-15 LTS
                OpenJDK Runtime Environment Temurin-21.0.5+11 (build 21.0.5+11-LTS)
                OpenJDK 64-Bit Server VM Temurin-21.0.5+11 (build 21.0.5+11-LTS, mixed mode, sharing)
                """;
            var parsedArm = JavaScanner.ParseVersionOutput(armExe, temurinOutput, armPe);
            Assert.True(parsedArm.IsArm64);
            Assert.True(parsedArm.Is64Bit);
            Assert.Equal("ARM64", parsedArm.Architecture);
            Assert.Equal("arm64", parsedArm.NativeArch);

            var parsedX64 = JavaScanner.ParseVersionOutput(x64Exe, temurinOutput, x64Pe);
            Assert.False(parsedX64.IsArm64);
            Assert.True(parsedX64.Is64Bit);
            Assert.Equal("64位", parsedX64.Architecture);
            Assert.Equal("x64", parsedX64.NativeArch);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }
}
