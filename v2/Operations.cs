namespace DeoTis;
public record OpsNotice(string Id,string Kind,string Room,string OrderId,DateTimeOffset At,int Amount=0,int Count=0);
public static class Operations
{
 public static string Day(DateTimeOffset time)=>time.ToOffset(TimeSpan.FromHours(7)).ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);
 public static Dictionary<string,PaymentEvent> Receipts(MasterData d)
 {
  var orders=d.Orders.ToDictionary(o=>o.Id);
  return d.PaymentEvents.Where(e=>(e.Outcome=="Verified"||e.Outcome=="DemoCashVerified")&&e.Amount>0&&orders.TryGetValue(e.OrderId,out var o)&&o.Price==e.Amount&&o.PaymentReference==e.Reference&&(o.State=="Authorized"||o.State=="Completed"))
   .GroupBy(e=>e.OrderId).ToDictionary(g=>g.Key,g=>g.OrderBy(e=>e.At).First());
 }
 public static void Backfill(MasterData d){var receipts=Receipts(d);foreach(var o in d.Orders)if(o.PaidAt==null&&receipts.TryGetValue(o.Id,out var e))o.PaidAt=e.At;}
 public static object Report(MasterData d)
 {
  var day=Day(DateTimeOffset.UtcNow);var receipts=Receipts(d);var orders=d.Orders;
  var today=receipts.Values.Where(e=>Day(e.At)==day).ToArray();
  return new{day,timeZone="Asia/Ho_Chi_Minh",demo=true,todayRevenue=today.Sum(e=>(long)e.Amount),totalRevenue=receipts.Values.Sum(e=>(long)e.Amount),todayPayments=today.Length,
   todayCompleted=orders.Count(o=>o.CompletedAt is {} t&&Day(t)==day),pending=orders.Count(o=>o.State=="Pending"),
   rooms=d.Rooms.Select(r=>new{r.Id,r.Name,revenue=orders.Where(o=>o.Room==r.Id&&receipts.ContainsKey(o.Id)&&Day(receipts[o.Id].At)==day).Sum(o=>(long)receipts[o.Id].Amount),payments=orders.Count(o=>o.Room==r.Id&&receipts.ContainsKey(o.Id)&&Day(receipts[o.Id].At)==day)}).ToArray()};
 }
 public static OpsNotice[] Notices(MasterData d)
 {
  var receipts=Receipts(d);var result=new List<OpsNotice>();
  foreach(var o in d.Orders){
   if(receipts.TryGetValue(o.Id,out var e))result.Add(new("paid:"+o.Id,"PaymentVerified",o.Room,o.Id,e.At,e.Amount));
   if(o.CapturedAt is {} c)result.Add(new("capture:"+o.Id,"CaptureComplete",o.Room,o.Id,c,Count:o.Snapshot.Shots));
   if(o.RetakeAt is {} r)result.Add(new("retake:"+o.Id,"RetakeComplete",o.Room,o.Id,r,Count:o.RetakeCount));
   if(o.CompletedAt is {} t)result.Add(new("complete:"+o.Id,"SessionComplete",o.Room,o.Id,t));
  }
  foreach(var t in d.SupportTickets)result.Add(new("support:"+t.Id,"SupportRequest",t.Room,t.OrderId??"",t.Created));
  return result.OrderByDescending(n=>n.At).ThenBy(n=>n.Id,StringComparer.Ordinal).Take(200).ToArray();
 }
 public static void QueueCapture(ClientData d,bool retake)
 {
  if(d.Active==null)return;
  var kind=retake?"RetakeComplete":"CaptureComplete";
  if(!d.PendingCaptureNotices.Any(n=>n.OrderId==d.Active.Id&&n.Kind==kind))
   d.PendingCaptureNotices.Add(new(d.Active.Id,kind,retake?d.RetakeTargets.Length:d.Active.Snapshot.Shots,DateTimeOffset.UtcNow));
 }
 public static void Receive(MasterData d,Room room,CaptureNotice[]? notices)
 {
  foreach(var n in (notices??[]).Take(50)){
   if(n==null||n.Kind is not ("CaptureComplete" or "RetakeComplete")||n.At==default)continue;
   var o=d.Orders.Find(o=>o.Id==n.OrderId&&o.Room==room.Id&&(o.State=="Authorized"||o.State=="Completed"));
   if(o==null||n.Count<1||n.Count>(n.Kind=="CaptureComplete"?o.Snapshot.Shots:4)||n.Kind=="CaptureComplete"&&n.Count!=o.Snapshot.Shots)continue;
   var at=n.At>=o.Created&&n.At<=DateTimeOffset.UtcNow.AddMinutes(5)?n.At:DateTimeOffset.UtcNow;
   if(n.Kind=="CaptureComplete")o.CapturedAt??=at;
   else if(o.RetakeAt==null){o.RetakeAt=at;o.RetakeCount=n.Count;}
  }
 }
 public static string RoomState(string? state)=>state switch{
  "Idle"=>"Idle","Waiting"=>"Waiting","Capturing"=>"Capturing","Retaking"=>"Retaking","Review"=>"Review","Delivery"=>"Delivery","Finishing"=>"Finishing","CaptureError"=>"CaptureError",_=>"Busy"};
}
