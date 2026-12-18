using System.Threading.Channels;

namespace NgernKao.Server;

// The tablets of each cashier PC: what they show now, and a channel per
// connected tablet for what they show next.
public sealed class TabletHub
{
    sealed class Screen
    {
        public string State = "";
        public long Seq;
        public readonly List<Channel<string>> Clients = [];
    }

    readonly object gate = new();
    readonly Dictionary<string, Screen> screens = [];

    Screen Of(string deviceId)
    {
        if (!screens.TryGetValue(deviceId, out var s)) screens[deviceId] = s = new Screen();
        return s;
    }

    // Shows json on that PC's tablets; returns its number, for After.
    public long Show(string deviceId, string json)
    {
        Channel<string>[] now;
        long seq;
        lock (gate)
        {
            var s = Of(deviceId);
            s.State = json;
            seq = ++s.Seq;
            now = s.Clients.ToArray();
        }
        foreach (var c in now) c.Writer.TryWrite(json);
        return seq;
    }

    // Shows json later, unless something else was shown meanwhile.
    public void After(string deviceId, long seq, TimeSpan delay, Func<string> json) =>
        _ = Task.Delay(delay).ContinueWith(_ =>
        {
            bool still;
            lock (gate) still = Of(deviceId).Seq == seq;
            if (still) Show(deviceId, json());
        });

    public int Count(string deviceId) { lock (gate) return screens.TryGetValue(deviceId, out var s) ? s.Clients.Count : 0; }

    public (Channel<string> Channel, string Now) Join(string deviceId, string idle)
    {
        var ch = Channel.CreateBounded<string>(new BoundedChannelOptions(16) { FullMode = BoundedChannelFullMode.DropOldest });
        lock (gate)
        {
            var s = Of(deviceId);
            if (s.State == "") s.State = idle;
            s.Clients.Add(ch);
            return (ch, s.State);
        }
    }

    public void Leave(string deviceId, Channel<string> ch)
    {
        lock (gate) Of(deviceId).Clients.Remove(ch);
        ch.Writer.TryComplete();
    }

    // A removed tablet or PC: its open pages stop.
    public void Drop(string deviceId)
    {
        Channel<string>[] now;
        lock (gate)
        {
            var s = Of(deviceId);
            now = s.Clients.ToArray();
            s.Clients.Clear();
        }
        foreach (var c in now) c.Writer.TryComplete();
    }
}
