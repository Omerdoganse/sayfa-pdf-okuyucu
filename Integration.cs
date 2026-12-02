using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

// Windows ile tümleşme: PDF dosya türü kaydı, varsayılan uygulama ve masaüstü kısayolu.
// Her şey kullanıcı profiline (HKCU) yazılır, yönetici izni gerekmez.
static class Integration {
    const string ProgId = "Sayfa.PDF";
    const string AppKey = @"Software\Sayfa";
    const string AppName = "Sayfa";
    const string FriendlyName = "Sayfa PDF Okuyucu";

    static string Exe { get { return Path.GetFullPath(Application.ExecutablePath); } }
    static string OpenCommand { get { return "\"" + Exe + "\" \"%1\""; } }
    static string IconRef { get { return "\"" + Exe + "\",0"; } }

    [DllImport("shell32.dll")]
    static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    static extern int AssocQueryString(int flags, int str, string assoc, string extra, StringBuilder output, ref uint size);

    public static void Register() {
        try {
            using (RegistryKey current = Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + ProgId + @"\shell\open\command"))
            using (RegistryKey apps = Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications")) {
                bool same = current != null && OpenCommand.Equals(current.GetValue("") as string, StringComparison.OrdinalIgnoreCase);
                if (same && apps != null && apps.GetValue(AppName) != null) return;
            }
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ProgId)) {
                key.SetValue("", "PDF Belgesi");
                key.SetValue("FriendlyTypeName", "PDF Belgesi");
                using (RegistryKey icon = key.CreateSubKey("DefaultIcon")) icon.SetValue("", IconRef);
                using (RegistryKey command = key.CreateSubKey(@"shell\open\command")) command.SetValue("", OpenCommand);
                using (RegistryKey app = key.CreateSubKey("Application")) {
                    app.SetValue("ApplicationName", FriendlyName);
                    app.SetValue("ApplicationIcon", IconRef);
                }
            }
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(@"Software\Classes\.pdf\OpenWithProgids"))
                key.SetValue(ProgId, new byte[0], RegistryValueKind.None);
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(@"Software\Classes\Applications\" + Path.GetFileName(Exe))) {
                key.SetValue("FriendlyAppName", FriendlyName);
                using (RegistryKey icon = key.CreateSubKey("DefaultIcon")) icon.SetValue("", IconRef);
                using (RegistryKey command = key.CreateSubKey(@"shell\open\command")) command.SetValue("", OpenCommand);
                using (RegistryKey types = key.CreateSubKey("SupportedTypes")) types.SetValue(".pdf", "");
            }
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(AppKey + @"\Capabilities")) {
                key.SetValue("ApplicationName", FriendlyName);
                key.SetValue("ApplicationDescription", "Türkçe PDF okuyucu ve düzenleyici");
                key.SetValue("ApplicationIcon", IconRef);
                using (RegistryKey files = key.CreateSubKey("FileAssociations")) files.SetValue(".pdf", ProgId);
            }
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications"))
                key.SetValue(AppName, AppKey + @"\Capabilities");
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        } catch (Exception) { }
    }

    public static bool IsDefault() {
        try {
            uint size = 1024;
            var output = new StringBuilder((int)size);
            if (AssocQueryString(0, 2, ".pdf", "open", output, ref size) != 0) return false;
            string exe = output.ToString();
            return exe.Length > 0 && String.Equals(Path.GetFullPath(exe), Exe, StringComparison.OrdinalIgnoreCase);
        } catch (Exception) { return false; }
    }

    public static void MakeDefault(IWin32Window owner) {
        Register();
        if (IsDefault()) {
            MessageBox.Show(owner, "Sayfa zaten varsayılan PDF uygulaman.", "Sayfa", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        try { Process.Start("ms-settings:defaultapps?registeredAppUser=" + AppName); }
        catch (Exception) {
            try { Process.Start("ms-settings:defaultapps"); } catch (Exception) { }
        }
        MessageBox.Show(owner,
            "Windows, varsayılan uygulamanın kullanıcı tarafından seçilmesini istiyor. Açılan Ayarlar penceresinde:\n\n" +
            "• Windows 11: Üstteki “Varsayılan olarak ayarla” düğmesine bas veya .pdf satırında “Sayfa PDF Okuyucu”yu seç.\n" +
            "• Windows 10: “Dosya türüne göre varsayılan uygulamaları seç” bölümünde .pdf için “Sayfa PDF Okuyucu”yu seç.",
            "Varsayılan PDF uygulaması", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    // İlk açılışta bir kez sorar. Kullanıcı hayır derse bir daha sormaz.
    public static void OfferDefault(IWin32Window owner) {
        try {
            if (IsDefault()) return;
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(AppKey)) {
                if (key.GetValue("DefaultAsked") != null) return;
                key.SetValue("DefaultAsked", 1, RegistryValueKind.DWord);
            }
            if (MessageBox.Show(owner, "PDF dosyaların her zaman Sayfa ile açılsın mı?", "Varsayılan PDF uygulaması",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) MakeDefault(owner);
        } catch (Exception) { }
    }

    // Masaüstü kısayolunu ilk açılışta oluşturur. EXE taşınırsa hedefini günceller.
    // Kullanıcı kısayolu silerse yeniden oluşturmaz.
    public static void EnsureShortcut() {
        try {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string link = Path.Combine(desktop, FriendlyName + ".lnk");
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(AppKey)) {
                bool created = key.GetValue("ShortcutCreated") != null;
                if (created && !File.Exists(link)) return;
                WriteShortcut(link);
                if (!created) key.SetValue("ShortcutCreated", 1, RegistryValueKind.DWord);
            }
        } catch (Exception) { }
    }

    static void WriteShortcut(string link) {
        Type type = Type.GetTypeFromProgID("WScript.Shell");
        object shell = Activator.CreateInstance(type);
        try {
            object shortcut = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { link });
            try {
                Type s = shortcut.GetType();
                string target = s.InvokeMember("TargetPath", BindingFlags.GetProperty, null, shortcut, null) as string;
                if (File.Exists(link) && String.Equals(target, Exe, StringComparison.OrdinalIgnoreCase)) return;
                s.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { Exe });
                s.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { Path.GetDirectoryName(Exe) });
                s.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { Exe + ",0" });
                s.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { "PDF oku ve düzenle" });
                s.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
            } finally { Marshal.FinalReleaseComObject(shortcut); }
        } finally { Marshal.FinalReleaseComObject(shell); }
    }
}
