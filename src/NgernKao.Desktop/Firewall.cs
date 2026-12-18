namespace NgernKao;

// Adds an inbound rule for one TCP port (private and domain networks), asking
// Windows for admin rights (UAC). Used for the tablet page and the server.
public static class Firewall
{
    public static void Allow(IWin32Window? owner, int port, string ruleName)
    {
        var cmd = $"/c netsh advfirewall firewall delete rule name=\"{ruleName}\" >nul & netsh advfirewall firewall add rule name=\"{ruleName}\" dir=in action=allow protocol=TCP localport={port} profile=private,domain";
        try
        {
            using var proc = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", cmd)
            {
                UseShellExecute = true, Verb = "runas", WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden,
            });
            proc?.WaitForExit(15000);
            MessageBox.Show(owner, proc?.ExitCode == 0 ? "เพิ่มกฎ Firewall สำหรับพอร์ต " + port + " แล้ว (Private / Domain network)" : "เพิ่มกฎ Firewall ไม่สำเร็จ", AppInfo.Title);
        }
        catch (Exception ex) { MessageBox.Show(owner, "ไม่ได้เพิ่มกฎ Firewall: " + ex.Message, AppInfo.Title); }
    }
}
