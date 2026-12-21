using TelaDois.Core.Android;

namespace TelaDois.Core.Tests.Android;

public class AdbLocatorTests
{
    [Fact]
    public void Prefere_o_caminho_configurado()
    {
        var found = AdbLocator.Find(@"D:\tools\adb.exe", @"C:\a", @"C:\Users\p\AppData\Local", p => p is @"D:\tools\adb.exe" or @"C:\a\adb.exe");
        Assert.Equal(@"D:\tools\adb.exe", found);
    }

    [Fact]
    public void Depois_procura_no_path()
    {
        var found = AdbLocator.Find(null, @"C:\x;""C:\platform tools"";C:\y", null, p => p == @"C:\platform tools\adb.exe");
        Assert.Equal(@"C:\platform tools\adb.exe", found);
    }

    [Fact]
    public void Por_fim_procura_no_sdk_do_android()
    {
        var found = AdbLocator.Find(@"D:\sumiu\adb.exe", "", @"C:\Users\p\AppData\Local", p => p == @"C:\Users\p\AppData\Local\Android\Sdk\platform-tools\adb.exe");
        Assert.Equal(@"C:\Users\p\AppData\Local\Android\Sdk\platform-tools\adb.exe", found);
    }

    [Fact]
    public void Sem_adb_devolve_null() => Assert.Null(AdbLocator.Find(null, @"C:\x", @"C:\l", _ => false));
}
