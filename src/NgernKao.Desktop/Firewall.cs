namespace NgernKao;

// Adds an inbound rule for one TCP port, asking Windows for admin rights
// (UAC). Used for the tablet page and the server. The rule holds on every
// network type, since Windows calls most shop networks "Public" and few shops
// change it, but only for PCs on the same local network as this one.
public static class Firewall
{
    public static void Allow(IWin32Window? owner, int port, string ruleName)
    {
        var cmd = $"/c netsh advfirewall firewall delete rule name=\"{ruleName}\" >nul & netsh advfirewall firewall add rule name=\"{ruleName}\" dir=in action=allow protocol=TCP localport={port} profile=any remoteip=localsubnet program=\"{Environment.ProcessPath}\"";
        try
        {
            using var proc = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", cmd)
            {
                UseShellExecute = true, Verb = "runas", WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden,
            });
            proc?.WaitForExit(15000);
            MessageBox.Show(owner, proc?.ExitCode == 0 ? "เพิ่มกฎ Firewall สำหรับพอร์ต " + port + " แล้ว (เฉพาะเครื่องในวงแลนเดียวกัน)" : "เพิ่มกฎ Firewall ไม่สำเร็จ", AppInfo.Title);
        }
        catch (Exception ex) { MessageBox.Show(owner, "ไม่ได้เพิ่มกฎ Firewall: " + ex.Message, AppInfo.Title); }
    }

    // Is a network this PC is connected to "Public" in Windows? (Windows' NetworkListManager.)
    public static bool OnPublicNetwork()
    {
        try
        {
            var t = Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B"));
            if (t == null) return false;
            dynamic nlm = Activator.CreateInstance(t)!;
            foreach (dynamic net in nlm.GetNetworks(1)) // connected networks
                if ((int)net.GetCategory() == 0) return true; // 0 public, 1 private, 2 domain
        }
        catch { }
        return false;
    }

    public static void OpenNetworkSettings()
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:network-status") { UseShellExecute = true })?.Dispose(); }
        catch { }
    }
}
