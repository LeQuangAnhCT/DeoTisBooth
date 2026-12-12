namespace DeoTis;
public static class CaptureFlow
{
 public static bool Running(ClientData d)=>d.Stage is "Capturing" or "Retaking";
 public static bool More(ClientData d)=>d.Active!=null&&(d.Stage=="Retaking"?d.RetakeDone<d.RetakeTargets.Length:d.Captured<d.Active.Snapshot.Shots);
 public static void Phase(ClientData d,string phase)
 {
  var t=d.Active!.Snapshot;
  d.CapturePhase=phase;
  d.NextCapture=DateTimeOffset.UtcNow.AddSeconds(phase=="Prepare"?t.PrepareSeconds:phase=="After"?t.AfterSeconds:t.Seconds);
 }
 public static void Upgrade(MasterData d)
 {
  if(d.CaptureTimingV2)return;
  d.GlobalTheme??=new GuestTheme();
  if(d.GlobalTheme.Seconds==3)d.GlobalTheme=d.GlobalTheme with{Seconds=5,Version=d.GlobalTheme.Version+1};
  foreach(var r in d.Rooms){
   if(r.Theme.Seconds==3)r.Theme=r.Theme with{Seconds=5,Version=r.Theme.Version+1};
   if(r.Overrides?.Seconds==3)r.Overrides=r.Overrides with{Seconds=5};
  }
  // Do not grant original-photo access retroactively to old orders.
  foreach(var o in d.Orders)o.Snapshot=o.Snapshot with{ShareAfterCapture=false};
  d.CaptureTimingV2=true;
 }
 public static void Recover(ClientData d)
 {
  if(!d.CaptureTimingV2){if(d.Active!=null)d.Active.Snapshot=d.Active.Snapshot with{ShareAfterCapture=false};d.CaptureTimingV2=true;}
  if(d.Active?.State!="Authorized"||!Running(d))return;
  // Never capture immediately after a restart.
  Phase(d,More(d)?"Prepare":"After");
 }
}
