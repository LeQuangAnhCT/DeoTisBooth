namespace DeoTis;

// Demo-only studio; immutable rendered revisions and originals remain local.
// Production must add frame manifests, full-resolution camera assets, crop/zoom,
// timers, entitlement ledger and secure cloud upload.
public static class Studio
{
    public static readonly string[] Frames = ["classic", "ivory", "noir"];
    public static readonly string[] Filters = ["original", "mono", "warm", "cool"];

    public static int Slots(Order o) => o.SlotCount > 0 ? o.SlotCount : Math.Min(4, o.Snapshot.Shots);
    public static bool ValidFrame(string? frame) => frame != null && Frames.Contains(frame);

    public static bool ValidDesign(ClientData d, DesignRequest x) =>
        d.Active != null && x.Name != null && x.Name.Trim().Length is > 0 and <= 60 &&
        !x.Name.Any(char.IsControl) && ValidFrame(x.Frame) && MasterModules.Options(d.Active.Snapshot).Frames.Contains(x.Frame) &&
        x.Slots != null && x.Filters != null && x.Slots.Length == Slots(d.Active) &&
        x.Filters.Length == x.Slots.Length && x.Slots.Distinct().Count() == x.Slots.Length &&
        x.Slots.All(i => i > 0 && i <= d.Captured) && x.Filters.All(f => MasterModules.Options(d.Active.Snapshot).Filters.Contains(f));

    public static string FileName(string folder, Design design)
    {
        if (!Guid.TryParseExact(design.Id, "N", out _) || design.Revision < 1)
            throw new InvalidDataException("Invalid design revision");
        return Path.Combine(folder, $"design-{design.Id}-{design.Revision}.jpg");
    }

    public static void EnsureDefault(ClientData d, string folder)
    {
        if (d.Designs.Count > 0 || d.Active == null) return;
        var slots = Enumerable.Range(1, Slots(d.Active)).ToArray();
        var design = new Design(Guid.NewGuid().ToString("N"), "Mẫu 1",
            MasterModules.Options(d.Active.Snapshot).Frames.Contains(d.InitialFrame) ? d.InitialFrame : MasterModules.Options(d.Active.Snapshot).Frames[0],
            slots, slots.Select(_ => "original").ToArray(), 1);
        DemoCamera.RenderDesign(folder, design);
        d.Designs.Add(design);
    }

    public static void Reset(ClientData d)
    {
        d.InitialFrame = "";
        d.Designs.Clear();
        d.Checkout.Clear();
        d.RetakeTargets = [];
        d.RetakeDone = 0;
        d.RetakeUsed = false;
        d.Retakes.Clear();
        d.Captured = 0;
        d.CapturePhase = "";
        d.ShareToken = "";
        SupportRules.Clear(d);
    }

    public static void Archive(ClientData d)
    {
        if (d.Active is {} o && !d.CompletedSessions.Any(s => s.OrderId == o.Id))
            d.CompletedSessions.Add(new(o.Id, d.Captured, d.Designs.ToList(),
                d.Checkout.ToList(), d.Retakes.ToList(), DateTimeOffset.UtcNow,d.ShareToken,o.Snapshot.ShareAfterCapture));
        Reset(d);
    }
}
