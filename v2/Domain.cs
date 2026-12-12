using System.Security.Cryptography;
using System.Text.Json;
namespace DeoTis;
public record GuestTheme(string Title="Make a memory.",string Background="#FFFFFF",string Image="",int Seconds=5,int Shots=3,int Price=0,int Version=1,Package[]? Catalog=null,int PrepareSeconds=5,int AfterSeconds=5,bool ShareAfterCapture=true,StudioSettings? StudioOptions=null,bool Accepting=true);
public record ThemeOverride(string? Title=null,string? Background=null,string? Image=null,int? Seconds=null,int? Shots=null,int? Price=null,int? PrepareSeconds=null,int? AfterSeconds=null,bool? ShareAfterCapture=null);
public record PackageCatalogRequest(Package[] Packages);
public record DemoCashRequest(int Amount,bool Confirm);
public record PublishRequest(string Target,string Title,string Background,string Image,int Seconds,int Shots,int Price,int PrepareSeconds=5,int AfterSeconds=5,bool ShareAfterCapture=true);
public record CreateRoomRequest(string Id,string Name);
public record RenameRoomRequest(string Name);
public record PairRequest(string Master,string Room,string Key);
public record PairCodeRequest(string Room,string Code);
public record SecurePairRequest(string Master,string Room,string Code,string Fingerprint);
public record SecurePairResult(string Room,string Key,GuestTheme Theme);
public record CaptureNotice(string OrderId,string Kind,int Count,DateTimeOffset At);
public record Heartbeat(string State,int AppliedVersion,string? OrderId=null,int Captured=0,CaptureNotice[]? Captures=null);
public record OrderRequest(string Id,int Version,string PackageId="basic",string Voucher="",int? ExpectedPrice=null);
public record StartRequest(string PackageId="basic",string Voucher="",int? ExpectedPrice=null);
public record DemoPaymentRequest(string Scenario="valid");
public record DemoWebhook(string OrderId,string LinkId,string Reference,int Amount,string Status,string Signature);
public record Package(string Id,string Name,int Shots,int Price,int Slots=0,int IncludedPrints=1,int MaxDesigns=5);
public record FrameRequest(string Frame);
public record SupportOpenRequest(string Id,string? OrderId,string Reason);
public record SupportMessageRequest(string Id,string Text);
public record SupportMessage(string Id,string Sender,string Text,DateTimeOffset At);
public sealed class SupportTicket {
 public string Id {get;set;}="";
 public string Room {get;set;}="";
 public string? OrderId {get;set;}
 public string State {get;set;}="Open";
 public DateTimeOffset Created {get;set;}=DateTimeOffset.UtcNow;
 public DateTimeOffset Updated {get;set;}=DateTimeOffset.UtcNow;
 public List<SupportMessage> Messages {get;set;}=[];
}
public record GuestSupportRequest(string Reason);
public record BackupRequest(string Passphrase);
public record DesignRequest(string? Id,string Name,string Frame,int[] Slots,string[] Filters,int Revision=0);
public record Design(string Id,string Name,string Frame,int[] Slots,string[] Filters,int Revision);
public record RetakeRequest(int[] Photos);
public record PrintSelection(string DesignId,int Copies);
public record CheckoutRequest(PrintSelection[] Selections);
public record CheckoutItem(string DesignId,int Revision,int Copies);
public record RetakeMapping(int Original,int Replacement);
public record CompletedSession(string OrderId,int Captured,List<Design> Designs,List<CheckoutItem> Checkout,List<RetakeMapping> Retakes,DateTimeOffset CompletedAt,string ShareToken="",bool ShareOriginals=false);
public record LoginRequest(string Password);
public sealed class Room {
 public string Id {get;set;}="";
 public string Name {get;set;}="";
 public bool Enabled {get;set;}=true;
 public bool Accepting {get;set;}=true;
 public bool SecureOnly {get;set;}
 public string Key {get;set;}=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
 public GuestTheme Theme {get;set;}=new();
 public ThemeOverride? Overrides {get;set;}
 public DateTimeOffset? Seen {get;set;}
 public string State {get;set;}="Idle";
 public string? ActiveOrderId {get;set;}
 public int Captured {get;set;}
 public int AppliedVersion {get;set;}
}
public sealed class Order {
 public string Id {get;set;}="";
 public string Room {get;set;}="";
 public int Price {get;set;}
 public int? BasePrice {get;set;}
 public string Voucher {get;set;}="";
 public string DiscountId {get;set;}="";
 public int? ExpectedPrice {get;set;}
 public int Version {get;set;}
 public GuestTheme Snapshot {get;set;}=new();
 public string State {get;set;}="Pending";
 public string PackageId {get;set;}="basic";
 public int SlotCount {get;set;}
 public int IncludedPrints {get;set;}=1;
 public int MaxDesigns {get;set;}=5;
 public string LinkId {get;set;}="";
 public DateTimeOffset Expires {get;set;}=DateTimeOffset.UtcNow.AddMinutes(5);
 public string PaymentReference {get;set;}="";
 public string PaymentMethod {get;set;}="";
 public DateTimeOffset Created {get;set;}=DateTimeOffset.UtcNow;
 public DateTimeOffset? PaidAt {get;set;}
 public DateTimeOffset? CapturedAt {get;set;}
 public DateTimeOffset? RetakeAt {get;set;}
 public int RetakeCount {get;set;}
 public DateTimeOffset? CompletedAt {get;set;}
 public DateTimeOffset? CancelledAt {get;set;}
}
public sealed class MasterData {
 public string Salt {get;set;}="";
 public string Hash {get;set;}="";
 public bool CaptureTimingV2 {get;set;}
 public GuestTheme? GlobalTheme {get;set;}
 public List<Room> Rooms {get;set;}=[new(){Id="01"},new(){Id="02"}];
 public List<Order> Orders {get;set;}=[];
 public string DemoSecret {get;set;}=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
 public List<PaymentEvent> PaymentEvents {get;set;}=[];
 public List<DiscountRule> Discounts {get;set;}=[];
 public int BusinessRevision {get;set;}
 public List<SessionMedia> Media {get;set;}=[];
 public AlertSettings Alerts {get;set;}=new();
 public DateTimeOffset? AlertSince {get;set;}
 public List<string> SentAlerts {get;set;}=[];
 public DateTimeOffset? LastAlertSent {get;set;}
 public string AlertStatus {get;set;}="NotConfigured";
 public ReleaseCheck? Release {get;set;}
 public List<SupportTicket> SupportTickets {get;set;}=[];
}
public sealed class ClientData {
 public string Master {get;set;}="";
 public string Fingerprint {get;set;}="";
 public string Room {get;set;}="";
 public string Key {get;set;}="";
 public GuestTheme Theme {get;set;}=new();
 public Order? Active {get;set;}
 public string Stage {get;set;}="Idle";
 public int Captured {get;set;}
 public string InitialFrame {get;set;}="";
 public List<Design> Designs {get;set;}=[];
 public List<CheckoutItem> Checkout {get;set;}=[];
 public int[] RetakeTargets {get;set;}=[];
 public int RetakeDone {get;set;}
 public bool RetakeUsed {get;set;}
 public List<RetakeMapping> Retakes {get;set;}=[];
 public List<CompletedSession> CompletedSessions {get;set;}=[];
 public List<string> SyncedMediaOrders {get;set;}=[];
 public List<CaptureNotice> PendingCaptureNotices {get;set;}=[];
 public string SupportId {get;set;}="";
 public string? SupportOrderId {get;set;}
 public DateTimeOffset? SupportOpened {get;set;}
 public bool CaptureTimingV2 {get;set;}
 public string CapturePhase {get;set;}="";
 public string ShareToken {get;set;}="";
 public DateTimeOffset NextCapture {get;set;}
 public string Error {get;set;}="";
}
public sealed record PaymentEvent(string Reference,string OrderId,int Amount,string Outcome,string Fingerprint,DateTimeOffset At);
public static class Rules {
 public static bool ValidRoomId(string? id)=>id!=null&&System.Text.RegularExpressions.Regex.IsMatch(id,@"\A[0-9]{2,12}\z");
 public static bool ValidRoomName(string? name)=>name!=null&&name.Trim().Length is >0 and <=80&&!name.Any(char.IsControl);
 public static Package[] Packages(GuestTheme t)=>t.Catalog??[new("basic","Classic",t.Shots,t.Price),new("plus","Premium",t.Shots,Math.Min(10000000,t.Price+20000))];
 public static bool ValidCatalog(Package[]? p)=>p!=null&&p.Length is >0 and <=100&&p.All(x=>x!=null&&x.Id!=null&&System.Text.RegularExpressions.Regex.IsMatch(x.Id,@"\A[a-z0-9_-]{1,40}\z")&&ValidRoomName(x.Name)&&x.Shots is >=1 and <=8&&x.Price is >=0 and <=10000000&&x.Slots>=0&&x.Slots<=Math.Min(4,x.Shots)&&x.IncludedPrints is >=1 and <=10&&x.MaxDesigns is >=1 and <=10)&&p.Select(x=>x.Id).Distinct(StringComparer.Ordinal).Count()==p.Length;
 public static ThemeOverride Diff(GuestTheme room,GuestTheme global)=>new(
  room.Title==global.Title?null:room.Title,room.Background==global.Background?null:room.Background,
  room.Image==global.Image?null:room.Image,room.Seconds==global.Seconds?null:room.Seconds,
  room.Shots==global.Shots?null:room.Shots,room.Price==global.Price?null:room.Price,
  room.PrepareSeconds==global.PrepareSeconds?null:room.PrepareSeconds,room.AfterSeconds==global.AfterSeconds?null:room.AfterSeconds,room.ShareAfterCapture==global.ShareAfterCapture?null:room.ShareAfterCapture);
 public static GuestTheme Resolve(GuestTheme global,ThemeOverride o,int version)=>global with{
  Title=o.Title??global.Title,Background=o.Background??global.Background,Image=o.Image??global.Image,
  Seconds=o.Seconds??global.Seconds,Shots=o.Shots??global.Shots,Price=o.Price??global.Price,PrepareSeconds=o.PrepareSeconds??global.PrepareSeconds,AfterSeconds=o.AfterSeconds??global.AfterSeconds,ShareAfterCapture=o.ShareAfterCapture??global.ShareAfterCapture,Version=version};
 public static bool ValidResolved(GuestTheme t)=>ValidTheme(new("all",t.Title,t.Background,t.Image,t.Seconds,t.Shots,t.Price,t.PrepareSeconds,t.AfterSeconds,t.ShareAfterCapture));
 public static void Expire(Order o){if(o.State=="Pending"&&DateTimeOffset.UtcNow>=o.Expires)o.State="Expired";}

 public static bool Same(string a,string b)=>CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(a),System.Text.Encoding.UTF8.GetBytes(b));
 public static string PasswordHash(string password,string salt)=>Convert.ToHexString(Rfc2898DeriveBytes.Pbkdf2(password,Convert.FromHexString(salt),600000,HashAlgorithmName.SHA256,32));
 public static bool ValidTheme(PublishRequest x)=>x.Title!=null && x.Background!=null && x.Image!=null && x.Title.Length is >0 and <=100 && System.Text.RegularExpressions.Regex.IsMatch(x.Background,"^#[0-9a-fA-F]{6}$") && x.Seconds is >=1 and <=30 && x.PrepareSeconds is >=1 and <=30 && x.AfterSeconds is >=1 and <=30 && x.Shots is >=1 and <=8 && x.Price is >=0 and <=10000000 && (x.Image=="" || ValidImage(x.Image));
 static bool ValidImage(string image){
  if(image.Length>2800000)return false;
  var split=image.IndexOf(','); if(split<0)return false;
  var kind=image[..split]; if(kind!="data:image/png;base64" && kind!="data:image/jpeg;base64")return false;
  try{var b=Convert.FromBase64String(image[(split+1)..]);return b.Length<=2000000 && (kind.Contains("png")?b.Length>=8 && b.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}):b.Length>=3 && b[0]==255 && b[1]==216 && b[2]==255);}catch{return false;}
 }
 public static bool Online(Room room)=>room.Seen is {} seen && DateTimeOffset.UtcNow-seen<TimeSpan.FromSeconds(15);
}
