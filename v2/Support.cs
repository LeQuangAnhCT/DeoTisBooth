namespace DeoTis;
public static class SupportRules
{
 public static bool ValidText(string? text)=>text!=null&&text.Trim().Length is >0 and <=500&&!text.Any(c=>char.IsControl(c)&&c!='\n'&&c!='\r'&&c!='\t');
 public static bool ValidId(string? id)=>Guid.TryParse(id,out _);
 public static void Expire(SupportTicket t){
  if(t.State=="Open"&&t.Updated<DateTimeOffset.UtcNow.AddMinutes(t.OrderId==null?-10:-120))Close(t);
 }
 public static void Close(SupportTicket t){t.State="Closed";t.Updated=DateTimeOffset.UtcNow;}
 public static IResult Add(SupportTicket t,SupportMessageRequest x,string sender){
  if(!ValidId(x.Id)||!ValidText(x.Text))return Results.BadRequest();
  var old=t.Messages.Find(m=>m.Id==x.Id);
  if(old!=null)return old.Sender==sender&&old.Text==x.Text.Trim()?Results.Ok(t):Results.Conflict();
  Expire(t);if(t.State!="Open")return Results.Conflict();
  if(t.Messages.Count>=200)return Results.Conflict(new{error="Support message limit reached"});
  t.Messages.Add(new(x.Id,sender,x.Text.Trim(),DateTimeOffset.UtcNow));t.Updated=DateTimeOffset.UtcNow;return Results.Ok(t);
 }
 public static void Clear(ClientData d){d.SupportId="";d.SupportOrderId=null;d.SupportOpened=null;}
}
