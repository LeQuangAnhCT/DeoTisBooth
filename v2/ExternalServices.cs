using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace DeoTis;

public record AlertSettings(bool Enabled=false,bool Offline=true,bool CaptureError=true,bool Support=true,bool PaymentError=true);
public record AlertItem(string Id,string Text,DateTimeOffset At);
public record ReleaseCheck(string Status,string Tag,DateTimeOffset CheckedAt,int AssetCount,bool Prerelease=false);
public static class ExternalServices
{
 static string Token=>Environment.GetEnvironmentVariable("DEOTIS_TELEGRAM_BOT_TOKEN")??"";
 static string Chat=>Environment.GetEnvironmentVariable("DEOTIS_TELEGRAM_CHAT_ID")??"";
 public static bool TelegramConfigured=>Regex.IsMatch(Token,@"\A[0-9]{5,20}:[A-Za-z0-9_-]{20,100}\z")&&Regex.IsMatch(Chat,@"\A-?[0-9]{1,20}\z");
 public static object TelegramStatus(MasterData d)=>new{configured=TelegramConfigured,settings=d.Alerts,lastSent=d.LastAlertSent,status=TelegramConfigured?d.AlertStatus:"NotConfigured"};
 public static IEnumerable<AlertItem> Candidates(MasterData d)
 {
  if(!d.Alerts.Enabled||d.AlertSince is not {} since)yield break;
  var now=DateTimeOffset.UtcNow;var floor=now.AddDays(-1)>since?now.AddDays(-1):since;
  if(d.Alerts.Offline)foreach(var r in d.Rooms.Where(r=>r.Enabled&&r.Seen is {} seen&&seen>=floor&&!Rules.Online(r)))
   yield return new("offline:"+r.Id+":"+r.Seen!.Value.UtcDateTime.Ticks,"Phòng "+r.Id+" mất kết nối Master.",r.Seen.Value);
  if(d.Alerts.CaptureError)foreach(var r in d.Rooms.Where(r=>r.Enabled&&Rules.Online(r)&&r.State=="CaptureError"&&r.ActiveOrderId!=null))
   if(d.Orders.Find(o=>o.Id==r.ActiveOrderId) is {} o&&o.Created>=floor)yield return new("capture-error:"+o.Id,"Phòng "+r.Id+" gặp lỗi chụp. Kiểm tra tại Master.",o.Created);
  if(d.Alerts.Support)foreach(var t in d.SupportTickets.Where(t=>t.Created>=floor&&t.State=="Open"))
   yield return new("support:"+t.Id,"Phòng "+t.Room+" cần hỗ trợ. Mở Master để phản hồi.",t.Created);
  if(d.Alerts.PaymentError)foreach(var e in d.PaymentEvents.Where(e=>e.At>=floor&&(e.Outcome is "ReviewMismatch" or "ReferenceConflict" or "ReviewLateOrAlreadyPaid" or "InvalidSignature" or "UnknownOrder")))
   if(d.Orders.Find(o=>o.Id==e.OrderId) is {} o)yield return new("payment:"+o.Id+":"+e.Outcome,"Phòng "+o.Room+" có giao dịch DEMO cần đối soát ("+e.Outcome+").",e.At);
 }
 public static async Task<bool> SendTelegram(string text,CancellationToken ct)
 {
  if(!TelegramConfigured)return false;
  try{
   using var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(12)};
   using var response=await http.PostAsJsonAsync("https://api.telegram.org/bot"+Token+"/sendMessage",new{chat_id=Chat,text="DeoTisBooth | "+text},ct);
   if(!response.IsSuccessStatusCode)return false;
   using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));return json.RootElement.TryGetProperty("ok",out var ok)&&ok.ValueKind==JsonValueKind.True;
  }catch{return false;} // never log token, full URL or Telegram response
 }
 public static async Task<ReleaseCheck> CheckRelease(CancellationToken ct)
 {
  var now=DateTimeOffset.UtcNow;
  try{
   using var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(12)};
   http.DefaultRequestHeaders.UserAgent.ParseAdd("DeoTisBooth-UpdateCheck/2.0");
   http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
   using var response=await http.GetAsync("https://api.github.com/repos/LeQuangAnhCT/DeoTisBooth/releases?per_page=10",ct);
   if(!response.IsSuccessStatusCode)return new("Unavailable","",now,0);
   using var doc=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
   foreach(var r in doc.RootElement.EnumerateArray()){
    if(r.GetProperty("draft").GetBoolean())continue;
    var tag=r.GetProperty("tag_name").GetString()??"";
    if(tag.Length>100)return new("Unavailable","",now,0);
    return new("Published",tag,now,r.GetProperty("assets").GetArrayLength(),r.GetProperty("prerelease").GetBoolean());
   }
   return new("NoRelease","",now,0);
  }catch{return new("Unavailable","",now,0);}
 }
}
