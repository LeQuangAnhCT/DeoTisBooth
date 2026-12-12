using System.Security.Cryptography;
using System.Text;
using System.Globalization;
using QRCoder;
namespace DeoTis;
// Deliberately isolated, non-bank test provider. Production payOS adapter must verify provider payloads with official SDK.
public static class DemoPayments
{
 public static string Fingerprint(DemoWebhook e)=>$"amount={e.Amount.ToString(CultureInfo.InvariantCulture)}&linkId={e.LinkId}&orderId={e.OrderId}&reference={e.Reference}&status={e.Status}";
 public static string Sign(DemoWebhook e,string secret)=>Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret),Encoding.UTF8.GetBytes(Fingerprint(e))));
 public static (int Code,string Outcome) Apply(MasterData d,DemoWebhook e)
 {
  void Log(string outcome,string fingerprint="")=>d.PaymentEvents.Add(new(e.Reference,e.OrderId,e.Amount,outcome,fingerprint,DateTimeOffset.UtcNow));
  bool Field(string? x)=>x!=null&&x.Length is >0 and <=100&&x.All(c=>char.IsAsciiLetterOrDigit(c)||c=='-'||c=='_');
  if(!Field(e.OrderId)||!Field(e.LinkId)||!Field(e.Reference)||!Field(e.Status)||e.Signature==null||e.Signature.Length!=64||!Rules.Same(Sign(e,d.DemoSecret),e.Signature.ToUpperInvariant())){Log("InvalidSignature");return(401,"InvalidSignature");}
  var fingerprint=Fingerprint(e);
  var previous=d.PaymentEvents.FirstOrDefault(x=>x.Reference==e.Reference&&x.Fingerprint!="");
  if(previous!=null){
   if(previous.Fingerprint==fingerprint){Log("Duplicate");return(200,"Duplicate");}
   Log("ReferenceConflict");return(409,"ReferenceConflict");
  }
  var o=d.Orders.Find(x=>x.Id==e.OrderId);
  if(o==null){Log("UnknownOrder",fingerprint);return(422,"UnknownOrder");}
  Rules.Expire(o);
  if(o.LinkId!=e.LinkId||e.Status!="PAID"||o.Price<=0||e.Amount!=o.Price){Log("ReviewMismatch",fingerprint);return(422,"ReviewMismatch");}
  if(o.State!="Pending"){Log("ReviewLateOrAlreadyPaid",fingerprint);return(409,"ReviewLateOrAlreadyPaid");}
  o.PaymentReference=e.Reference;o.PaymentMethod="DemoQr";o.State="Authorized";o.PaidAt=DateTimeOffset.UtcNow;Log("Verified",fingerprint);return(200,"Verified");
 }
 public static DemoWebhook Simulate(Order o,string scenario,string secret){
  var reference=scenario=="duplicate"&&o.PaymentReference!=""?o.PaymentReference:Guid.NewGuid().ToString("N");
  var e=new DemoWebhook(scenario=="wrong-order"?Guid.NewGuid().ToString():o.Id,o.LinkId,reference,scenario=="wrong-amount"?Math.Max(0,o.Price-1000):o.Price,"PAID","");
  return e with{Signature=scenario=="wrong-signature"?new string('0',64):Sign(e,secret)};
 }
 public static byte[] Qr(Order o){
  // Not a VietQR banking payload. Scanning yields plain demo text only.
  using var data=QRCodeGenerator.GenerateQrCode($"DEOTIS-DEMO:{o.Id}:{o.Price}:NOT-PAYABLE",QRCodeGenerator.ECCLevel.M);
  using var qr=new PngByteQRCode(data);return qr.GetGraphic(6);
 }
}
