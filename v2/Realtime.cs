using System.Text.Json;
using System.Net.Http;
namespace DeoTis;

// A coalescing, process-local invalidation signal. The database remains the
// source of truth. Subscribers always re-read authorized snapshots.
public sealed class ChangePulse
{
 private readonly object gate=new();
 private TaskCompletionSource<bool> next=New();
 private long version;
 private static TaskCompletionSource<bool> New()=>new(TaskCreationOptions.RunContinuationsAsynchronously);
 public long Version {get{lock(gate)return version;}}
 public void Pulse(){lock(gate){version++;var old=next;next=New();old.TrySetResult(true);}}
 public Task Wait(long observed,CancellationToken ct){
  lock(gate){if(observed!=version)return Task.CompletedTask;return next.Task.WaitAsync(TimeSpan.FromSeconds(2),ct);}
 }
 public static async Task Stream(HttpContext c,ChangePulse pulse,Func<string?> authorizedKey)
 {
  var ct=c.RequestAborted;var observed=pulse.Version;var key=authorizedKey();
  if(key==null){c.Response.StatusCode=403;return;}
  c.Response.ContentType="text/event-stream";
  c.Response.Headers["Cache-Control"]="no-store";
  c.Response.Headers["X-Accel-Buffering"]="no";
  try{
   await c.Response.WriteAsync("retry: 1000\ndata: changed\n\n",ct);
   await c.Response.Body.FlushAsync(ct);
   while(!ct.IsCancellationRequested){
    try{await pulse.Wait(observed,ct);}catch(TimeoutException){}
    observed=pulse.Version;
    var updated=authorizedKey(); // revalidate on each event / keepalive
    if(updated==null)return;
    var changed=updated!=key;key=updated;
    await c.Response.WriteAsync(changed?"data: changed\n\n":": heartbeat\n\n",ct);
    await c.Response.Body.FlushAsync(ct);
   }
  }catch(OperationCanceledException)when(ct.IsCancellationRequested){}catch(IOException){}
 }
 public static string AdminKey(MasterData d)=>JsonSerializer.Serialize(new{
  global=d.GlobalTheme?.Version,business=d.BusinessRevision,alerts=d.AlertStatus,lastAlert=d.LastAlertSent,day=Operations.Day(DateTimeOffset.UtcNow),
  rooms=d.Rooms.Select(r=>new{r.Id,r.Name,r.Enabled,r.Accepting,r.SecureOnly,r.Key,r.State,r.ActiveOrderId,r.Captured,r.AppliedVersion,version=r.Theme.Version,online=Rules.Online(r)}),
  orders=d.Orders.Select(o=>new{o.Id,o.State,o.PaymentReference,o.PaymentMethod,o.Expires,o.PaidAt,o.CapturedAt,o.RetakeAt,o.CompletedAt,o.CancelledAt}),
  payments=d.PaymentEvents.Count,media=d.Media.Select(m=>new{m.OrderId,count=m.Uploaded.Count,expected=m.Files.Length}),
  tickets=d.SupportTickets.Select(t=>new{t.Id,t.State,t.Updated,count=t.Messages.Count})
 });
 public static string DeviceKey(MasterData d,Room r)=>JsonSerializer.Serialize(new{
  version=r.Theme.Version,r.Accepting,business=d.BusinessRevision,
  orders=d.Orders.Where(o=>o.Room==r.Id).Select(o=>new{o.Id,o.State,o.PaymentReference,o.PaymentMethod,o.Expires}),
  tickets=d.SupportTickets.Where(t=>t.Room==r.Id).Select(t=>new{t.Id,t.State,t.Updated,count=t.Messages.Count})
 });
 public static string GalleryKey(ShareGrant g)=>JsonSerializer.Serialize(new{g.OriginalCount,g.Checkout});
 public static string Identity(ClientData d)=>d.Master+"\n"+d.Room+"\n"+d.Key+"\n"+d.Fingerprint;
 public static void Wake(SemaphoreSlim signal){try{signal.Release();}catch(SemaphoreFullException){}}
}
