using System.Globalization;
using System.Text;
namespace DeoTis;
public record StudioSettings(string[] Frames,string[] Filters,bool Audio=false);
public record RoomIntake(bool Accepting);
public record DiscountRule(string Id,string Kind,string Name,string Mode,int Value,bool Enabled=true,string Room="",string Package="",DateTimeOffset? From=null,DateTimeOffset? Until=null,int Limit=0);
public record QuoteRequest(string PackageId,string Voucher="");
public record PriceQuote(int BasePrice,int Price,string DiscountId,string Voucher,string Label);
public static class MasterModules
{
 public static StudioSettings DefaultStudio()=>new(Studio.Frames.ToArray(),Studio.Filters.ToArray(),false);
 public static StudioSettings Options(GuestTheme t)=>t.StudioOptions??DefaultStudio();
 public static bool ValidStudio(StudioSettings? s)=>s!=null&&s.Frames!=null&&s.Filters!=null&&s.Frames.Length is >=1 and <=3&&s.Filters.Length is >=1 and <=4&&s.Frames.Distinct().Count()==s.Frames.Length&&s.Filters.Distinct().Count()==s.Filters.Length&&s.Frames.All(Studio.ValidFrame)&&s.Filters.All(f=>Studio.Filters.Contains(f))&&s.Filters.Contains("original");
 public static bool ValidRule(MasterData d,DiscountRule? x)=>x!=null&&x.Id!=null&&System.Text.RegularExpressions.Regex.IsMatch(x.Id,@"\A[A-Z0-9_-]{1,40}\z")&&x.Kind is "voucher" or "promotion"&&Rules.ValidRoomName(x.Name)&&x.Mode is "percent" or "fixed"&&x.Value>=1&&x.Value<=(x.Mode=="percent"?100:10000000)&&x.Limit is >=0 and <=1000000&&x.Room!=null&&x.Package!=null&&(x.Room==""||d.Rooms.Any(r=>r.Id==x.Room&&r.Enabled))&&(x.Package==""||Rules.Packages(d.GlobalTheme??new()).Any(p=>p.Id==x.Package))&&(x.From==null||x.Until==null||x.From<x.Until);
 public static bool Available(MasterData d,DiscountRule r,Room room,Package p,DateTimeOffset now)=>r.Enabled&&(r.Room==""||r.Room==room.Id)&&(r.Package==""||r.Package==p.Id)&&(r.From==null||r.From<=now)&&(r.Until==null||now<r.Until)&&(r.Limit==0||d.Orders.Count(o=>o.DiscountId==r.Id&&(o.State=="Authorized"||o.State=="Completed"||o.State=="Pending"&&o.Expires>now))<r.Limit);
 public static string VoucherError(MasterData d,Room room,Package p,string? code)
 {
  var normalized=(code??"").Trim().ToUpperInvariant();var now=DateTimeOffset.UtcNow;
  var r=d.Discounts.FirstOrDefault(x=>x.Kind=="voucher"&&x.Id==normalized);
  if(r==null)return "Mã voucher không tồn tại";
  if(!r.Enabled)return "Voucher đã ngừng sử dụng";
  if(r.From is {} from&&from>now)return "Voucher chưa đến thời gian sử dụng";
  if(r.Until is {} until&&now>=until)return "Voucher đã hết hạn";
  if(r.Room!=""&&r.Room!=room.Id||r.Package!=""&&r.Package!=p.Id)return "Voucher không áp dụng cho phòng hoặc gói này";
  return "Voucher đã hết lượt sử dụng";
 }
 public static PriceQuote? Quote(MasterData d,Room room,Package p,string? code)
 {
  var now=DateTimeOffset.UtcNow;code=(code??"").Trim().ToUpperInvariant();
  var rules=d.Discounts.Where(r=>Available(d,r,room,p,now)).ToArray();
  var voucher=code==""?null:rules.FirstOrDefault(r=>r.Kind=="voucher"&&r.Id==code);
  if(code!=""&&voucher==null)return null;
  int Off(DiscountRule r)=>Math.Min(p.Price,r.Mode=="percent"?(int)((long)p.Price*r.Value/100):r.Value);
  var best=rules.Where(r=>r.Kind=="promotion"||r==voucher).OrderByDescending(Off).ThenBy(r=>r.Id,StringComparer.Ordinal).FirstOrDefault();
  if(best==null||Off(best)==0)return new(p.Price,p.Price,"","","");
  return new(p.Price,p.Price-Off(best),best.Id,best.Kind=="voucher"?best.Id:"",best.Name);
 }
 public static object Gallery(MasterData d)=>d.Orders.Where(o=>o.CapturedAt!=null||o.CompletedAt!=null||o.State=="Completed").OrderByDescending(o=>o.Created).Take(500).Select(o=>new{o.Id,o.Room,o.PackageId,o.Created,o.CapturedAt,o.CompletedAt,o.State,plannedPhotos=o.Snapshot.Shots,retakes=o.RetakeCount,media=d.Media.Find(m=>m.OrderId==o.Id),storage=d.Media.Any(m=>m.OrderId==o.Id&&m.Uploaded.Count==m.Files.Length)?"MasterSynced":"ClientLocal"}).ToArray();
 public static byte[] RevenueCsv(MasterData d)
 {
  var receipts=Operations.Receipts(d);
  var b=new StringBuilder("order_id,room,package,paid_at_vietnam,amount_vnd,method,mode\r\n");
  foreach(var o in d.Orders.Where(o=>receipts.ContainsKey(o.Id)).OrderByDescending(o=>receipts[o.Id].At)){
   var e=receipts[o.Id];
   string Cell(string s){if(s.Length>0&&"=+-@\t\r".Contains(s[0]))s="'"+s;return "\""+s.Replace("\"","\"\"")+"\"";}
   b.Append(string.Join(",",Cell(o.Id),Cell(o.Room),Cell(o.PackageId),Cell(e.At.ToOffset(TimeSpan.FromHours(7)).ToString("yyyy-MM-dd HH:mm:ss zzz",CultureInfo.InvariantCulture)),e.Amount.ToString(CultureInfo.InvariantCulture),Cell(o.PaymentMethod),"Demo")).Append("\r\n");
  }
  return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(b.ToString())).ToArray();
 }
}
