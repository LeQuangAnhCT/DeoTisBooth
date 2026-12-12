using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Net.Http.Json;
using System.Collections.Concurrent;
using DeoTis;
var mode=Environment.GetEnvironmentVariable("DEOTIS_MODE")??(Environment.ProcessPath?.Contains("Client",StringComparison.OrdinalIgnoreCase)==true?"client":"master");
var clientMode=mode.Equals("client",StringComparison.OrdinalIgnoreCase);
var port=int.TryParse(Environment.GetEnvironmentVariable("DEOTIS_PORT"),out var p)?p:clientMode?5081:5080;
var root=Environment.GetEnvironmentVariable("DEOTIS_DATA")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DeoTisBooth",clientMode?"Client":"Master");
if(args.Length>0&&args[0]=="--restore-db"){
 if(clientMode||args.Length!=2||string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DEOTIS_DATA"))){Console.Error.WriteLine("Restore requires Master mode, --restore-db <file>, and explicit DEOTIS_DATA pointing to a fresh folder.");Environment.ExitCode=2;return;}
 try{
  Console.WriteLine("Enter backup passphrase (input redirected or hidden):");
  string pass;
  if(Console.IsInputRedirected)pass=Console.ReadLine()??"";
  else{var chars=new System.Text.StringBuilder();while(true){var k=Console.ReadKey(true);if(k.Key==ConsoleKey.Enter)break;if(k.Key==ConsoleKey.Backspace){if(chars.Length>0)chars.Length--;}else if(!char.IsControl(k.KeyChar)&&chars.Length<200)chars.Append(k.KeyChar);}Console.WriteLine();pass=chars.ToString();}
  BackupEnvelope.RestoreMaster(root,args[1],pass);Console.WriteLine("Database restored to fresh folder. Do not connect rooms until identity/order reconciliation.");
 }catch(Exception e){Console.Error.WriteLine("Restore failed: "+e.Message);Environment.ExitCode=1;}return;
}
var tlsPort=int.TryParse(Environment.GetEnvironmentVariable("DEOTIS_TLS_PORT"),out var tp)?tp:5443;
var legacyLan=Environment.GetEnvironmentVariable("DEOTIS_ALLOW_LEGACY_LAN")=="1";
using var masterCert=!clientMode&&OperatingSystem.IsWindows()?LanIdentity.LoadOrCreate(root):null;
var fingerprint=masterCert?.GetCertHashString(HashAlgorithmName.SHA256)??"";
var builder=WebApplication.CreateBuilder(new WebApplicationOptions{Args=args,ContentRootPath=AppContext.BaseDirectory,WebRootPath="wwwroot"});
var httpUrl=clientMode||legacyLan?$"http://0.0.0.0:{port}":$"http://127.0.0.1:{port}";
builder.WebHost.UseUrls(masterCert==null?httpUrl:httpUrl+$";https://0.0.0.0:{tlsPort}");
builder.WebHost.ConfigureKestrel(o=>{o.Limits.MaxRequestBodySize=3_000_000;if(masterCert!=null)o.ConfigureHttpsDefaults(h=>h.ServerCertificate=masterCert);});
var app=builder.Build();
app.Use(async(ctx,next)=>{
 ctx.Response.Headers["Cache-Control"]="no-store";
 ctx.Response.Headers["X-Content-Type-Options"]="nosniff";
 ctx.Response.Headers["Content-Security-Policy"]="default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'";
 var local=ctx.Connection.RemoteIpAddress is {} ip && IPAddress.IsLoopback(ip) && (ctx.Request.Host.Host=="127.0.0.1"||ctx.Request.Host.Host=="localhost");
 var devicePath=ctx.Request.Path.StartsWithSegments("/api/device");
 ctx.Response.Headers["Referrer-Policy"]="no-referrer";
 var shareRoute=clientMode&&PhotoShare.PublicRoute(ctx);
 if(!shareRoute&&((clientMode||!devicePath)&&!local || ctx.Request.IsHttps&&!devicePath || !ctx.Request.IsHttps&&!local&&!legacyLan)){ctx.Response.StatusCode=403;return;}
 if(local && ctx.Request.Method!="GET" && ctx.Request.Method!="HEAD"){
  var origin=ctx.Request.Headers.Origin.ToString();if(origin!="" && origin!=$"{ctx.Request.Scheme}://{ctx.Request.Host}"){ctx.Response.StatusCode=403;return;}
  if(ctx.Request.Headers["Sec-Fetch-Site"]=="cross-site"){ctx.Response.StatusCode=403;return;}
 }
 await next();
});
app.UseStaticFiles();
if(Environment.GetEnvironmentVariable("DEOTIS_DESKTOP_NONCE") is {Length:>0} nonce){
 app.MapGet("/api/desktop/ready",()=>Results.Text(nonce));
 if(int.TryParse(Environment.GetEnvironmentVariable("DEOTIS_DESKTOP_PARENT"),out var parentId)){
  _=Task.Run(async()=>{
   while(!app.Lifetime.ApplicationStopping.IsCancellationRequested){
    try{using var parent=System.Diagnostics.Process.GetProcessById(parentId);if(parent.HasExited)break;}catch{break;}
    await Task.Delay(1500);
   }
   app.Lifetime.StopApplication();
  });
 }
}
var sessions=new ConcurrentDictionary<string,DateTimeOffset>();
bool Admin(HttpContext c)=>c.Request.Cookies.TryGetValue("dt_admin",out var token)&&sessions.TryGetValue(token,out var expires)&&expires>DateTimeOffset.UtcNow;
IResult Denied()=>Results.StatusCode(403);
if(!clientMode){
 var store=new Store<MasterData>(Path.Combine(root,"master.json"));
 var masterEvents=new ChangePulse();store.Changed=masterEvents.Pulse;
 // Upgrade old preview orders without resetting configuration.
 store.Write(d=>{CaptureFlow.Upgrade(d);Operations.Backfill(d);d.GlobalTheme??=new GuestTheme();foreach(var room in d.Rooms){if(string.IsNullOrWhiteSpace(room.Name))room.Name="Phòng "+room.Id;room.Overrides??=Rules.Diff(room.Theme,d.GlobalTheme);}foreach(var o in d.Orders.Where(o=>o.LinkId=="")){o.LinkId=Guid.NewGuid().ToString("N");if(o.State=="Pending")o.Expires=DateTimeOffset.UtcNow.AddMinutes(5);}return true;});
 var attempts=new Queue<DateTimeOffset>();var authLock=new object();var pairing=new PairingCodes();
 app.MapGet("/",()=>Results.Redirect("/admin.html"));
 app.MapGet("/api/auth/status",(HttpContext c)=>new{setup=store.Read(d=>d.Hash==""),authenticated=Admin(c)});
 app.MapPost("/api/auth/login",(LoginRequest x,HttpContext c)=>{
  if(x.Password.Length<10||x.Password.Length>200)return Results.BadRequest(new{error="Password must be 10–200 characters"});
  lock(authLock){
   while(attempts.TryPeek(out var t)&&DateTimeOffset.UtcNow-t>TimeSpan.FromMinutes(5))attempts.Dequeue();
   if(attempts.Count>=8)return Results.StatusCode(429);
   var d=store.Read(d=>d);
   if(d.Hash==""){store.Write(m=>{m.Salt=Convert.ToHexString(RandomNumberGenerator.GetBytes(16));m.Hash=Rules.PasswordHash(x.Password,m.Salt);return true;});}
   else if(!Rules.Same(d.Hash,Rules.PasswordHash(x.Password,d.Salt))){attempts.Enqueue(DateTimeOffset.UtcNow);return Results.StatusCode(401);}
   attempts.Clear();
   foreach(var key in sessions.Where(k=>k.Value<=DateTimeOffset.UtcNow).Select(k=>k.Key))sessions.TryRemove(key,out _);
   var token=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));sessions[token]=DateTimeOffset.UtcNow.AddHours(8);
   c.Response.Cookies.Append("dt_admin",token,new CookieOptions{HttpOnly=true,SameSite=SameSiteMode.Strict,Path="/",MaxAge=TimeSpan.FromHours(8)});
   return Results.Ok();
  }
 });
 app.MapPost("/api/auth/logout",(HttpContext c)=>{if(c.Request.Cookies.TryGetValue("dt_admin",out var token))sessions.TryRemove(token,out _);c.Response.Cookies.Delete("dt_admin");return Results.Ok();});
 app.MapGet("/api/admin/events",(HttpContext c)=>ChangePulse.Stream(c,masterEvents,()=>Admin(c)?store.Read(ChangePulse.AdminKey):null));
 app.MapGet("/api/admin/state",(HttpContext c)=>!Admin(c)?Denied():Results.Ok(store.Read(d=>new{rooms=d.Rooms.Select(r=>new{r.Id,r.Name,r.Enabled,r.SecureOnly,Key=r.SecureOnly?"":r.Key,r.State,r.Accepting,r.ActiveOrderId,r.Captured,online=r.Enabled&&Rules.Online(r),r.AppliedVersion,r.Theme,r.Overrides}),globalTheme=d.GlobalTheme,orders=d.Orders.OrderByDescending(o=>o.Created).Take(100),reports=Operations.Report(d),businessRevision=d.BusinessRevision,telegram=ExternalServices.TelegramStatus(d),release=d.Release,discounts=d.Discounts,studioOptions=MasterModules.Options(d.GlobalTheme??new()),gallery=MasterModules.Gallery(d),notifications=Operations.Notices(d),paymentEvents=d.PaymentEvents.TakeLast(100).Reverse(),tls=new{port=tlsPort,fingerprint,legacyLan},total=d.Orders.Count(o=>o.State=="Completed")})));
 app.MapGet("/api/admin/reports",(HttpContext c)=>!Admin(c)?Denied():Results.Ok(store.Read(Operations.Report)));
 app.MapGet("/api/admin/notifications",(HttpContext c)=>!Admin(c)?Denied():Results.Ok(store.Read(Operations.Notices)));
 app.MapGet("/api/admin/telegram",(HttpContext c)=>!Admin(c)?Denied():Results.Ok(store.Read(ExternalServices.TelegramStatus)));
 app.MapPost("/api/admin/telegram",(AlertSettings x,HttpContext c)=>{
  if(!Admin(c))return Denied();if(x.Enabled&&!ExternalServices.TelegramConfigured)return Results.Conflict(new{error="Telegram credentials not configured"});
  return store.Write<IResult>(d=>{if(x.Enabled&&!d.Alerts.Enabled){d.AlertSince=DateTimeOffset.UtcNow;d.AlertStatus="Ready";}d.Alerts=x;d.BusinessRevision++;return Results.Ok(ExternalServices.TelegramStatus(d));});
 });
 app.MapPost("/api/admin/telegram/test",async(HttpContext c)=>{
  if(!Admin(c))return Denied();if(!ExternalServices.TelegramConfigured)return Results.Conflict(new{error="Telegram credentials not configured"});
  bool sent=await ExternalServices.SendTelegram("Thông báo kiểm tra kết nối.",c.RequestAborted);
  return sent?Results.Ok(new{sent=true}):Results.StatusCode(503);
 });
 app.MapGet("/api/admin/updates",(HttpContext c)=>!Admin(c)?Denied():Results.Ok(store.Read(d=>new{release=d.Release,autoInstall=false,reason="Signed installer and rollback not configured"})));
 app.MapPost("/api/admin/updates/check",async(HttpContext c)=>{
  if(!Admin(c))return Denied();
  var check=await ExternalServices.CheckRelease(c.RequestAborted);
  return store.Write<IResult>(d=>{d.Release=check;d.BusinessRevision++;return Results.Ok(check);});
 });
 app.MapGet("/api/admin/vouchers",(HttpContext c)=>!Admin(c)?Denied():Results.Ok(store.Read(d=>d.Discounts.Where(x=>x.Kind=="voucher").ToArray())));
 app.MapGet("/api/admin/promotions",(HttpContext c)=>!Admin(c)?Denied():Results.Ok(store.Read(d=>d.Discounts.Where(x=>x.Kind=="promotion").ToArray())));
 app.MapPost("/api/admin/discounts",(DiscountRule x,HttpContext c)=>{
  if(!Admin(c))return Denied();
  return store.Write<IResult>(d=>{if(!MasterModules.ValidRule(d,x))return Results.BadRequest();var old=d.Discounts.Find(r=>r.Id==x.Id);if(old!=null&&old.Kind!=x.Kind)return Results.Conflict();if(old==null&&d.Discounts.Count>=200)return Results.Conflict();if(old!=null)d.Discounts.Remove(old);d.Discounts.Add(x);d.BusinessRevision++;return Results.Ok(true);});
 });
 app.MapGet("/api/admin/studio",(HttpContext c)=>!Admin(c)?Denied():Results.Ok(store.Read(d=>MasterModules.Options(d.GlobalTheme??new()))));
 app.MapPost("/api/admin/studio",(StudioSettings x,HttpContext c)=>{
  if(!Admin(c))return Denied();if(!MasterModules.ValidStudio(x))return Results.BadRequest();
  return store.Write<IResult>(d=>{var g=d.GlobalTheme??new GuestTheme();d.GlobalTheme=g with{StudioOptions=x,Version=g.Version+1};foreach(var r in d.Rooms.Where(r=>r.Enabled))r.Theme=Rules.Resolve(d.GlobalTheme,r.Overrides??new(),r.Theme.Version+1);d.BusinessRevision++;return Results.Ok(true);});
 });
 app.MapGet("/api/admin/gallery",(HttpContext c)=>!Admin(c)?Denied():Results.Ok(store.Read(MasterModules.Gallery)));
 app.MapGet("/api/admin/gallery/{id}/{key}",(string id,string key,HttpContext c)=>{
  if(!Admin(c))return Denied();if(!MediaSync.ValidKey(key)||!Guid.TryParse(id,out _))return Results.BadRequest();
  if(!store.Read(d=>d.Media.Any(m=>m.OrderId==id&&m.Uploaded.Contains(key))))return Results.NotFound();
  var path=MediaSync.Destination(root,id,key);return File.Exists(path)?Results.File(path,"image/jpeg"):Results.NotFound();
 });
 app.MapPost("/api/device/media/{id}",(string id,MediaManifest x,HttpContext c)=>store.Write<IResult>(d=>{
  var r=Authenticate(d,c);if(r==null)return Denied();var o=d.Orders.Find(o=>o.Id==id&&o.Room==r.Id&&o.State=="Completed");
  if(o==null)return Results.NotFound();if(!MediaSync.Valid(o,x))return Results.BadRequest();
  var prior=d.Media.Find(m=>m.OrderId==id);if(prior!=null)return prior.Files.SequenceEqual(x.Files)?Results.Ok(prior):Results.Conflict();
  var manifest=new SessionMedia{OrderId=id,Files=x.Files};d.Media.Add(manifest);return Results.Ok(manifest);
 }));
 app.MapPost("/api/device/media/{id}/{key}",async(string id,string key,HttpContext c)=>{
  if(!MediaSync.ValidKey(key)||!Guid.TryParse(id,out _))return Results.BadRequest();
  var allowed=store.Read(d=>{var r=Authenticate(d,c);var o=r==null?null:d.Orders.Find(o=>o.Id==id&&o.Room==r.Id&&o.State=="Completed");return o==null?null:d.Media.Find(m=>m.OrderId==id)?.Files.FirstOrDefault(f=>f.Key==key);});
  if(allowed==null)return Denied();
  if(c.Request.ContentLength!=allowed.Bytes||allowed.Bytes>MediaSync.MaxBytes||c.Request.ContentType!="image/jpeg")return Results.BadRequest();
  var size=c.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();if(size!=null&&!size.IsReadOnly)size.MaxRequestBodySize=MediaSync.MaxBytes;
  using var buffer=new MemoryStream((int)allowed.Bytes);await c.Request.Body.CopyToAsync(buffer,c.RequestAborted);var data=buffer.ToArray();
  if(data.LongLength!=allowed.Bytes||data[0]!=255||data[1]!=216||data[^2]!=255||data[^1]!=217||MediaSync.Digest(data)!=allowed.Sha256)return Results.BadRequest();
  return store.Write<IResult>(d=>{
   var r=Authenticate(d,c);if(r==null||!d.Orders.Any(o=>o.Id==id&&o.Room==r.Id&&o.State=="Completed"))return Denied();
   var m=d.Media.Find(m=>m.OrderId==id);if(m==null||!m.Files.Contains(allowed))return Results.Conflict();
   var path=MediaSync.Destination(root,id,key);Directory.CreateDirectory(Path.GetDirectoryName(path)!);
   var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";try{File.WriteAllBytes(temp,data);File.Move(temp,path,true);}finally{if(File.Exists(temp))File.Delete(temp);}
   if(!m.Uploaded.Contains(key))m.Uploaded.Add(key);return Results.Ok(true);
  });
 });
 app.MapGet("/api/admin/reports/export",(HttpContext c)=>!Admin(c)?Denied():Results.File(store.Read(MasterModules.RevenueCsv),"text/csv; charset=utf-8","deotis-revenue-demo.csv"));
 app.MapPost("/api/admin/rooms/{id}/intake",(string id,RoomIntake x,HttpContext c)=>{
  if(!Admin(c))return Denied();
  return store.Write<IResult>(d=>{var r=d.Rooms.Find(r=>r.Id==id&&r.Enabled);if(r==null)return Results.NotFound();if(r.Accepting!=x.Accepting){r.Accepting=x.Accepting;r.Theme=r.Theme with{Version=r.Theme.Version+1};}return Results.Ok(true);});
 });
 app.MapPost("/api/admin/rooms",(CreateRoomRequest x,HttpContext c)=>{
  if(!Admin(c))return Denied();
  if(!Rules.ValidRoomId(x.Id)||!Rules.ValidRoomName(x.Name))return Results.BadRequest();
  return store.Write<IResult>(d=>{
   if(d.Rooms.Any(r=>r.Id==x.Id))return Results.Conflict(new{error="Room ID already exists"});
   var r=new Room{Id=x.Id,Name=x.Name.Trim(),Theme=(d.GlobalTheme??new GuestTheme()) with{Version=1},Overrides=new ThemeOverride()};
   d.Rooms.Add(r);return Results.Ok(new{r.Id,r.Name});
  });
 });
 app.MapPost("/api/admin/rooms/{id}/rename",(string id,RenameRoomRequest x,HttpContext c)=>{
  if(!Admin(c))return Denied();if(!Rules.ValidRoomName(x.Name))return Results.BadRequest();
  return store.Write<IResult>(d=>{var r=d.Rooms.Find(r=>r.Id==id);if(r==null)return Results.NotFound();r.Name=x.Name.Trim();return Results.Ok();});
 });
 app.MapPost("/api/admin/rooms/{id}/archive",(string id,HttpContext c)=>{
  if(!Admin(c))return Denied();
  return store.Write<IResult>(d=>{
   var r=d.Rooms.Find(r=>r.Id==id);if(r==null)return Results.NotFound();
   foreach(var o in d.Orders.Where(o=>o.Room==id))Rules.Expire(o);
   if(d.Orders.Any(o=>o.Room==id&&(o.State=="Pending"||o.State=="Authorized"))||(Rules.Online(r)&&r.State!="Idle"))return Results.Conflict(new{error="Active session"});
   r.Enabled=false;r.State="Archived";r.Seen=null;return Results.Ok();
  });
 });
 app.MapPost("/api/admin/publish",(PublishRequest x,HttpContext c)=>{
  if(!Admin(c))return Denied();if(!Rules.ValidTheme(x)||x.Target!="all"&&!Rules.ValidRoomId(x.Target))return Results.BadRequest();
  return store.Write<IResult>(d=>{
   if(x.Target!="all"&&!d.Rooms.Any(r=>r.Id==x.Target&&r.Enabled))return Results.NotFound();
   var global=d.GlobalTheme??new GuestTheme();
   if(x.Target=="all"){
    d.GlobalTheme=global with{Title=x.Title,Background=x.Background,Image=x.Image,Seconds=x.Seconds,Shots=x.Shots,Price=x.Price,PrepareSeconds=x.PrepareSeconds,AfterSeconds=x.AfterSeconds,ShareAfterCapture=x.ShareAfterCapture,Version=global.Version+1};
    foreach(var r in d.Rooms.Where(r=>r.Enabled))r.Theme=Rules.Resolve(d.GlobalTheme,r.Overrides??new(),r.Theme.Version+1);
   }else{
    var r=d.Rooms.Single(r=>r.Id==x.Target&&r.Enabled);
    var wanted=new GuestTheme(x.Title,x.Background,x.Image,x.Seconds,x.Shots,x.Price,PrepareSeconds:x.PrepareSeconds,AfterSeconds:x.AfterSeconds,ShareAfterCapture:x.ShareAfterCapture);
    r.Overrides=Rules.Diff(wanted,global);r.Theme=Rules.Resolve(global,r.Overrides,r.Theme.Version+1);
   }
   return Results.Ok(true);
  });
 });
 app.MapPost("/api/admin/rooms/{id}/overrides",(string id,ThemeOverride x,HttpContext c)=>{
  if(!Admin(c))return Denied();
  return store.Write<IResult>(d=>{
   var r=d.Rooms.Find(r=>r.Enabled&&r.Id==id);if(r==null)return Results.NotFound();
   var effective=Rules.Resolve(d.GlobalTheme??new GuestTheme(),x,r.Theme.Version+1);
   if(!Rules.ValidResolved(effective))return Results.BadRequest();
   r.Overrides=x;r.Theme=effective;return Results.Ok(true);
  });
 });
 app.MapPost("/api/admin/packages",(PackageCatalogRequest x,HttpContext c)=>{
  if(!Admin(c))return Denied();if(!Rules.ValidCatalog(x.Packages))return Results.BadRequest();
  return store.Write<IResult>(d=>{
   var global=d.GlobalTheme??new GuestTheme();
   d.GlobalTheme=global with{Catalog=x.Packages.Select(p=>p with{Name=p.Name.Trim()}).ToArray(),Version=global.Version+1};
   foreach(var r in d.Rooms.Where(r=>r.Enabled))r.Theme=Rules.Resolve(d.GlobalTheme,r.Overrides??new(),r.Theme.Version+1);
   return Results.Ok(true);
  });
 });
 app.MapPost("/api/admin/demo-cash/{id}",(string id,DemoCashRequest x,HttpContext c)=>{
  if(!Admin(c))return Denied();if(!x.Confirm||x.Amount<=0)return Results.BadRequest();
  return store.Write<IResult>(d=>{
   var o=d.Orders.Find(o=>o.Id==id);if(o==null)return Results.NotFound();
   Rules.Expire(o);
   if(o.Price!=x.Amount)return Results.StatusCode(422);
   if(o.PaymentMethod=="DemoCash"&&(o.State=="Authorized"||o.State=="Completed"))return Results.Ok(new{outcome="Duplicate"});
   if(o.State!="Pending")return Results.Conflict();
   o.PaymentReference="cash-"+Guid.NewGuid().ToString("N");o.PaymentMethod="DemoCash";o.State="Authorized";o.PaidAt=DateTimeOffset.UtcNow;
   d.PaymentEvents.Add(new(o.PaymentReference,o.Id,o.Price,"DemoCashVerified","demo-cash",DateTimeOffset.UtcNow));
   return Results.Ok(new{outcome="DemoCashVerified"});
  });
 });
 IResult ProcessWebhook(MasterData d,DemoWebhook e){var result=DemoPayments.Apply(d,e);return Results.Json(new{outcome=result.Outcome},statusCode:result.Code);}
 app.MapPost("/api/payment/demo-webhook",(DemoWebhook e)=>store.Write<IResult>(d=>ProcessWebhook(d,e)));
 app.MapPost("/api/admin/demo-payment/{id}",(string id,DemoPaymentRequest x,HttpContext c)=>{
  if(!Admin(c))return Denied();
  return store.Write<IResult>(d=>{
   var o=d.Orders.Find(o=>o.Id==id);if(o==null)return Results.NotFound();
   if(x.Scenario=="expire"){if(o.State!="Pending")return Results.Conflict();o.Expires=DateTimeOffset.UtcNow;Rules.Expire(o);return Results.Ok(new{outcome="Expired"});}
   if(!new[]{"valid","duplicate","wrong-amount","wrong-signature","wrong-order"}.Contains(x.Scenario))return Results.BadRequest();
   if(x.Scenario=="duplicate"&&o.PaymentReference=="")return Results.Conflict();
   return ProcessWebhook(d,DemoPayments.Simulate(o,x.Scenario,d.DemoSecret));
  });
 });
 bool CanPair(MasterData d,Room r)=>r.Enabled&&!Rules.Online(r)&&!d.Orders.Any(o=>o.Room==r.Id&&(o.State=="Authorized"||o.State=="Pending"&&o.Expires>DateTimeOffset.UtcNow));
 app.MapPost("/api/admin/rooms/{id}/pair-code",(string id,HttpContext c)=>{
  if(!Admin(c))return Denied();if(masterCert==null)return Results.StatusCode(503);
  var allowed=store.Read(d=>d.Rooms.Find(r=>r.Id==id) is {} r&&CanPair(d,r));
  if(!allowed)return Results.Conflict(new{error="Room must be offline and have no active order"});
  var code=pairing.Issue(id);return Results.Ok(new{code=code.Code,expires=code.Expires,fingerprint,port=tlsPort});
 });
 app.MapPost("/api/device/pair",(PairCodeRequest x,HttpContext c)=>{
  if(!c.Request.IsHttps||masterCert==null)return Denied();
  if(!Rules.ValidRoomId(x.Room)||!LanIdentity.ValidCode(x.Code))return Results.BadRequest();
  int status=pairing.Consume(x.Room,x.Code);if(status!=200)return Results.StatusCode(status);
  return store.Write<IResult>(d=>{
   var r=d.Rooms.Find(r=>r.Id==x.Room);if(r==null||!CanPair(d,r))return Results.Conflict();
   r.Key=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));r.SecureOnly=true;r.Seen=null;
   return Results.Ok(new SecurePairResult(r.Id,r.Key,r.Theme));
  });
 });
 Room? Authenticate(MasterData d,HttpContext c){
  var room=c.Request.Headers["X-Room"].ToString();var key=c.Request.Headers["X-Device-Key"].ToString();return d.Rooms.Find(r=>r.Enabled&&(!r.SecureOnly||c.Request.IsHttps)&&r.Id==room&&Rules.Same(r.Key,key));
 }
 app.MapGet("/api/device/events",(HttpContext c)=>ChangePulse.Stream(c,masterEvents,()=>store.Read(d=>Authenticate(d,c) is {} r?ChangePulse.DeviceKey(d,r):null)));
 // Optional outbound alerts: no guest images, chat content, or routine revenue.
 _=Task.Run(async()=>{
  var ct=app.Lifetime.ApplicationStopping;
  while(!ct.IsCancellationRequested){
   try{
    var observed=masterEvents.Version;
    var next=ExternalServices.TelegramConfigured?store.Read(d=>ExternalServices.Candidates(d).Where(e=>!d.SentAlerts.Contains(e.Id)).OrderBy(e=>e.At).FirstOrDefault()):null;
    if(next!=null){
     bool ok=await ExternalServices.SendTelegram(next.Text,ct);
     store.Write(d=>{d.AlertStatus=ok?"Sent":"Retry";if(ok){d.LastAlertSent=DateTimeOffset.UtcNow;if(!d.SentAlerts.Contains(next.Id))d.SentAlerts.Add(next.Id);}return true;});
     await Task.Delay(ok?1500:30000,ct);
    }else{try{await masterEvents.Wait(observed,ct);}catch(TimeoutException){}}
   }catch(OperationCanceledException)when(ct.IsCancellationRequested){break;}catch{await Task.Delay(30000,ct);}
  }
 });
 // Expire orders/support even when nobody has a dashboard open.
 _=Task.Run(async()=>{
  var ct=app.Lifetime.ApplicationStopping;
  while(!ct.IsCancellationRequested){
   try{
    var now=DateTimeOffset.UtcNow;
    if(store.Read(d=>d.Orders.Any(o=>o.State=="Pending"&&o.Expires<=now)||d.SupportTickets.Any(t=>t.State=="Open"&&t.Updated<now.AddMinutes(t.OrderId==null?-10:-120))))
     store.Write(d=>{foreach(var o in d.Orders)Rules.Expire(o);foreach(var t in d.SupportTickets)SupportRules.Expire(t);return true;});
    await Task.Delay(1000,ct);
   }catch(OperationCanceledException)when(ct.IsCancellationRequested){break;}catch(Exception e){Console.Error.WriteLine(e.Message);await Task.Delay(1000,ct);}
  }
 });
 app.MapPost("/api/admin/backup/export",(BackupRequest x,HttpContext c)=>{
  if(!Admin(c))return Denied();if(!BackupEnvelope.ValidPassphrase(x.Passphrase))return Results.BadRequest();
  try{return Results.File(BackupEnvelope.Seal(store.ExportSnapshot(),x.Passphrase),"application/octet-stream","DeoTis-Master-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+".dtbackup");}
  catch(InvalidDataException){return Results.StatusCode(413);}
 });
 app.MapGet("/api/admin/support",(HttpContext c)=>!Admin(c)?Denied():Results.Ok(store.Write(d=>{foreach(var t in d.SupportTickets)SupportRules.Expire(t);return d.SupportTickets.OrderByDescending(t=>t.Updated).Take(100).ToList();})));
 app.MapPost("/api/admin/support/{id}/reply",(string id,SupportMessageRequest x,HttpContext c)=>{
  if(!Admin(c))return Denied();return store.Write<IResult>(d=>{var t=d.SupportTickets.Find(t=>t.Id==id);return t==null?Results.NotFound():SupportRules.Add(t,x,"Admin");});
 });
 app.MapPost("/api/admin/support/{id}/close",(string id,HttpContext c)=>{
  if(!Admin(c))return Denied();return store.Write<IResult>(d=>{var t=d.SupportTickets.Find(t=>t.Id==id);if(t==null)return Results.NotFound();if(t.State!="Closed")SupportRules.Close(t);return Results.Ok();});
 });
 app.MapPost("/api/device/support/open",(SupportOpenRequest x,HttpContext c)=>store.Write<IResult>(d=>{
  var r=Authenticate(d,c);if(r==null)return Denied();
  if(!SupportRules.ValidId(x.Id)||!SupportRules.ValidText(x.Reason))return Results.BadRequest();
  var existing=d.SupportTickets.Find(t=>t.Id==x.Id);
  if(existing!=null)return existing.Room==r.Id&&existing.OrderId==x.OrderId?Results.Ok(existing):Denied();
  if(x.OrderId!=null&&!d.Orders.Any(o=>o.Id==x.OrderId&&o.Room==r.Id&&(o.State=="Pending"||o.State=="Authorized")))return Results.Conflict();
  foreach(var t in d.SupportTickets.Where(t=>t.Room==r.Id&&t.State=="Open"))SupportRules.Expire(t);
  if(d.SupportTickets.Count(t=>t.Room==r.Id&&t.State=="Open")>=3)return Results.StatusCode(429);
  var ticket=new SupportTicket{Id=x.Id,Room=r.Id,OrderId=x.OrderId};
  ticket.Messages.Add(new(Guid.NewGuid().ToString(),"Guest",x.Reason.Trim(),DateTimeOffset.UtcNow));d.SupportTickets.Add(ticket);return Results.Ok(ticket);
 }));
 app.MapGet("/api/device/support/{id}",(string id,HttpContext c)=>store.Write<IResult>(d=>{
  var r=Authenticate(d,c);if(r==null)return Denied();var t=d.SupportTickets.Find(t=>t.Id==id&&t.Room==r.Id);if(t==null)return Results.NotFound();SupportRules.Expire(t);return Results.Ok(t);
 }));
 app.MapPost("/api/device/support/{id}/message",(string id,SupportMessageRequest x,HttpContext c)=>store.Write<IResult>(d=>{
  var r=Authenticate(d,c);if(r==null)return Denied();var t=d.SupportTickets.Find(t=>t.Id==id&&t.Room==r.Id);return t==null?Results.NotFound():SupportRules.Add(t,x,"Guest");
 }));
 app.MapPost("/api/device/support/{id}/close",(string id,HttpContext c)=>store.Write<IResult>(d=>{
  var r=Authenticate(d,c);if(r==null)return Denied();var t=d.SupportTickets.Find(t=>t.Id==id&&t.Room==r.Id);if(t==null)return Results.NotFound();if(t.State!="Closed")SupportRules.Close(t);return Results.Ok(t);
 }));
 app.MapPost("/api/device/heartbeat",(Heartbeat x,HttpContext c)=>store.Write<IResult>(d=>{
  var r=Authenticate(d,c);if(r==null)return Denied();foreach(var order in d.Orders.Where(o=>o.Room==r.Id))Rules.Expire(order);r.Seen=DateTimeOffset.UtcNow;r.State=Operations.RoomState(x.State);r.AppliedVersion=x.AppliedVersion;
  var active=d.Orders.Find(o=>o.Id==x.OrderId&&o.Room==r.Id&&(o.State=="Pending"||o.State=="Authorized"));
  r.ActiveOrderId=active?.Id;r.Captured=active==null?0:Math.Clamp(x.Captured,0,active.Snapshot.Shots+4);Operations.Receive(d,r,x.Captures);return Results.Ok(r.Theme with{Accepting=r.Accepting});
 }));
 app.MapPost("/api/device/quote",(QuoteRequest x,HttpContext c)=>store.Read<IResult>(d=>{
  var r=Authenticate(d,c);if(r==null)return Denied();if(!r.Accepting)return Results.Conflict(new{error="Phòng đã khóa nhận khách"});
  var p=Rules.Packages(r.Theme).FirstOrDefault(p=>p.Id==x.PackageId);if(p==null)return Results.BadRequest();
  var q=MasterModules.Quote(d,r,p,x.Voucher);return q==null?Results.BadRequest(new{error=MasterModules.VoucherError(d,r,p,x.Voucher)}):Results.Ok(q);
 }));
 app.MapPost("/api/device/orders",(OrderRequest x,HttpContext c)=>store.Write<IResult>(d=>{
  var r=Authenticate(d,c);if(r==null)return Denied();if(!Guid.TryParse(x.Id,out _))return Results.BadRequest();
  var existing=d.Orders.Find(o=>o.Id==x.Id);if(existing!=null)return existing.Room==r.Id?Results.Ok(existing):Denied();
  if(!r.Accepting)return Results.Conflict(new{error="Room locked for new sessions"});
  if(r.Theme.Version!=x.Version)return Results.Conflict(new{error="Config changed; retry after sync"});
  foreach(var old in d.Orders.Where(o=>o.Room==r.Id))Rules.Expire(old);
  if(d.Orders.Any(o=>o.Room==r.Id&&(o.State=="Pending"||o.State=="Authorized")))return Results.Conflict(new{error="Room has active order"});
  var pack=Rules.Packages(r.Theme).FirstOrDefault(p=>p.Id==x.PackageId);if(pack==null)return Results.BadRequest();
  var q=MasterModules.Quote(d,r,pack,x.Voucher);if(q==null)return Results.BadRequest(new{error=MasterModules.VoucherError(d,r,pack,x.Voucher)});if(x.ExpectedPrice is {} expected&&expected!=q.Price)return Results.Conflict(new{error="Price changed; confirm new quote"});
  var o=new Order{Id=x.Id,Room=r.Id,PackageId=pack.Id,LinkId=Guid.NewGuid().ToString("N"),Price=q.Price,BasePrice=q.BasePrice,Voucher=q.Voucher,DiscountId=q.DiscountId,SlotCount=pack.Slots,IncludedPrints=pack.IncludedPrints,MaxDesigns=pack.MaxDesigns,Version=r.Theme.Version,Snapshot=r.Theme with{Price=q.Price,Shots=pack.Shots},State=q.Price==0?"Authorized":"Pending"};d.Orders.Add(o);return Results.Ok(o);
 }));
 app.MapGet("/api/device/orders/{id}",(string id,HttpContext c)=>store.Write<IResult>(d=>{var r=Authenticate(d,c);if(r==null)return Denied();var o=d.Orders.Find(o=>o.Id==id&&o.Room==r.Id);if(o==null)return Results.NotFound();Rules.Expire(o);return Results.Ok(o);}));
 app.MapPost("/api/device/orders/{id}/{action}",(string id,string action,HttpContext c)=>store.Write<IResult>(d=>{
  var r=Authenticate(d,c);if(r==null)return Denied();var o=d.Orders.Find(o=>o.Id==id&&o.Room==r.Id);if(o==null)return Results.NotFound();
  Rules.Expire(o);
  if(action=="complete"&&o.State=="Authorized"){o.State="Completed";o.CompletedAt=DateTimeOffset.UtcNow;}
  else if(action=="cancel"&&o.State=="Pending"){o.State="Cancelled";o.CancelledAt=DateTimeOffset.UtcNow;}
  else if(!(action=="complete"&&o.State=="Completed"||action=="cancel"&&(o.State=="Cancelled"||o.State=="Expired")))return Results.Conflict();
  if(o.State=="Completed"||o.State=="Cancelled"||o.State=="Expired")foreach(var t in d.SupportTickets.Where(t=>t.OrderId==o.Id&&t.State=="Open"))SupportRules.Close(t);
  return Results.Ok(o);
 }));
}else{
 var store=new Store<ClientData>(Path.Combine(root,"client.json"));
 store.Write(d=>{CaptureFlow.Recover(d);if(d.Active?.State=="Authorized"&&d.Captured>0)PhotoShare.EnsureToken(d);return true;});
 var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false}){Timeout=TimeSpan.FromSeconds(4)};
 var gate=new SemaphoreSlim(1,1);bool online=false;
 var clientEvents=new ChangePulse();var syncWake=new SemaphoreSlim(0,1);
 store.Changed=()=>{clientEvents.Pulse();ChangePulse.Wake(syncWake);};
 void SetOnline(bool value){if(online!=value){online=value;clientEvents.Pulse();}}
 async Task<T?> Remote<T>(ClientData d,string path,HttpMethod method,object? body=null,Action<HttpStatusCode>? status=null,Action<string>? failure=null){
  using var req=new HttpRequestMessage(method,d.Master.TrimEnd('/')+"/api/device/"+path);req.Headers.Add("X-Room",d.Room);req.Headers.Add("X-Device-Key",d.Key);if(body!=null)req.Content=JsonContent.Create(body);
  try{using var pinned=d.Master.StartsWith("https://",StringComparison.OrdinalIgnoreCase)?LanIdentity.PinnedClient(d.Fingerprint):null;using var res=await (pinned??http).SendAsync(req);status?.Invoke(res.StatusCode);if(!res.IsSuccessStatusCode){if(failure!=null)try{var err=await res.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();if(err.TryGetProperty("error",out var e)&&e.ValueKind==System.Text.Json.JsonValueKind.String)failure(e.GetString()??"");}catch{}return default;}return await res.Content.ReadFromJsonAsync<T>();}catch{return default;}
 }
 app.MapGet("/",()=>Results.Redirect("/guest.html"));
 app.MapGet("/api/client/support",async()=>{
  var d=store.Read(d=>d);if(d.SupportId==""||d.SupportOrderId!=d.Active?.Id)return Results.Ok(new{ticket=(SupportTicket?)null});
  if(d.SupportOrderId==null&&d.SupportOpened<DateTimeOffset.UtcNow.AddMinutes(-10))return Results.Ok(new{ticket=(SupportTicket?)null});
  var t=await Remote<SupportTicket>(d,"support/"+d.SupportId,HttpMethod.Get);
  if(t==null)return Results.StatusCode(503);
  // Re-read context after network I/O so a previous guest's response cannot
  // become visible after a session transition.
  if(!store.Read(s=>s.SupportId==d.SupportId&&s.Active?.Id==d.SupportOrderId))return Results.Ok(new{ticket=(SupportTicket?)null});
  return Results.Ok(new{ticket=t});
 });
 app.MapPost("/api/client/support/open",async(GuestSupportRequest x)=>{
  if(!SupportRules.ValidText(x.Reason))return Results.BadRequest();
  await gate.WaitAsync();try{
   var d=store.Read(d=>d);if(d.Key==""||!online)return Results.StatusCode(503);
   if(d.SupportId!=""&&d.SupportOrderId==d.Active?.Id&&(d.SupportOrderId!=null||d.SupportOpened>=DateTimeOffset.UtcNow.AddMinutes(-10))){
    var existing=await Remote<SupportTicket>(d,"support/"+d.SupportId,HttpMethod.Get);
    if(existing?.State=="Open")return Results.Ok(existing);
   }
   // Persist context before opening the ticket; retries use the same UUID
   // unless the previous ticket was confirmed closed or has expired.
   if(d.SupportId==""||d.SupportOrderId!=d.Active?.Id||d.SupportOpened<DateTimeOffset.UtcNow.AddMinutes(-10)){
    d=store.Write(s=>{s.SupportId=Guid.NewGuid().ToString();s.SupportOrderId=s.Active?.Id;s.SupportOpened=DateTimeOffset.UtcNow;return s;});
   }
   var t=await Remote<SupportTicket>(d,"support/open",HttpMethod.Post,new SupportOpenRequest(d.SupportId,d.SupportOrderId,x.Reason));
   if(t==null)return Results.StatusCode(503);
   if(t.State=="Closed"){store.Write(s=>{SupportRules.Clear(s);return true;});return Results.Conflict(new{error="Ticket closed; open a new request"});}
   return Results.Ok(t);
  }finally{gate.Release();}
 });
 app.MapPost("/api/client/support/message",async(SupportMessageRequest x)=>{
  if(!SupportRules.ValidId(x.Id)||!SupportRules.ValidText(x.Text))return Results.BadRequest();
  await gate.WaitAsync();try{
   var d=store.Read(d=>d);if(d.SupportId==""||d.SupportOrderId!=d.Active?.Id)return Results.Conflict();
   if(d.SupportOrderId==null&&d.SupportOpened<DateTimeOffset.UtcNow.AddMinutes(-10))return Results.Conflict();
   var t=await Remote<SupportTicket>(d,"support/"+d.SupportId+"/message",HttpMethod.Post,x);return t==null?Results.StatusCode(503):Results.Ok(t);
  }finally{gate.Release();}
 });
 app.MapPost("/api/client/support/close",async()=>{
  await gate.WaitAsync();try{
   var d=store.Read(d=>d);
   if(d.SupportId!="")await Remote<SupportTicket>(d,"support/"+d.SupportId+"/close",HttpMethod.Post);
   store.Write(s=>{SupportRules.Clear(s);return true;});return Results.Ok();
  }finally{gate.Release();}
 });
 app.MapGet("/api/client/events",(HttpContext c)=>ChangePulse.Stream(c,clientEvents,()=>clientEvents.Version.ToString()));
 app.MapGet("/api/client/state",()=>store.Read(d=>new{paired=d.Key!="",secure=d.Fingerprint!="",d.Room,online,d.Theme,d.Active,d.Stage,d.Captured,d.NextCapture,d.CapturePhase,shareUrl=PhotoShare.Url(d,port),d.Error,d.InitialFrame,d.Designs,d.Checkout,d.RetakeTargets,d.RetakeDone,d.RetakeUsed,d.Retakes,frames=MasterModules.Options(d.Active?.Snapshot??d.Theme).Frames,filters=MasterModules.Options(d.Active?.Snapshot??d.Theme).Filters,packages=Rules.Packages(d.Theme),sample=File.Exists(Path.Combine(root,"sample.jpg"))}));
 app.MapGet("/api/client/share-qr",(HttpContext c)=>store.Read<IResult>(d=>d.Active!=null&&c.Request.Query["order"]==d.Active.Id&&PhotoShare.Url(d,port) is {} url?Results.File(PhotoShare.Qr(url),"image/png"):Results.NotFound()));
 app.MapGet("/share/{token}/events",(string token,HttpContext c)=>ChangePulse.Stream(c,clientEvents,()=>store.Read(d=>PhotoShare.Grant(d,token) is {} g?ChangePulse.GalleryKey(g):null)));
 app.MapGet("/share/{token}",(string token)=>store.Read<IResult>(d=>PhotoShare.Grant(d,token) is {} grant?Results.Content(PhotoShare.Page(token,grant),"text/html; charset=utf-8"):Results.NotFound()));
 app.MapGet("/share/{token}/photo/{index:int}",(string token,int index)=>store.Read<IResult>(d=>{
  var grant=PhotoShare.Grant(d,token);if(grant==null||index<1||index>grant.OriginalCount)return Results.NotFound();
  var file=Path.Combine(DemoCamera.Folder(root,grant.OrderId),$"photo-{index}.jpg");return File.Exists(file)?Results.File(file,"image/jpeg"):Results.NotFound();
 }));
 app.MapGet("/share/{token}/design/{id}",(string token,string id)=>store.Read<IResult>(d=>{
  var grant=PhotoShare.Grant(d,token);if(grant==null)return Results.NotFound();var item=grant.Checkout.Find(x=>x.DesignId==id);if(item==null)return Results.NotFound();
  var design=grant.Designs.Find(x=>x.Id==id&&x.Revision==item.Revision);if(design==null)return Results.NotFound();var file=Studio.FileName(DemoCamera.Folder(root,grant.OrderId),design);return File.Exists(file)?Results.File(file,"image/jpeg"):Results.NotFound();
 }));
 app.MapGet("/api/client/qr",()=>store.Read<IResult>(d=>d.Active is {State:"Pending"} o?Results.File(DemoPayments.Qr(o),"image/png"):Results.NotFound()));
 app.MapGet("/api/client/photo/{name}",(string name,HttpContext c)=>store.Read<IResult>(d=>{
  var requestedOrder=c.Request.Query["order"].ToString();
  if(d.Active==null||requestedOrder!=d.Active.Id||!System.Text.RegularExpressions.Regex.IsMatch(name,@"\Aphoto-[1-9][0-9]?\.jpg\z"))return Results.NotFound();
  if(!int.TryParse(name.AsSpan(6,name.Length-10),out var index)||index>d.Captured)return Results.NotFound();
  var file=Path.Combine(DemoCamera.Folder(root,d.Active.Id),name);return File.Exists(file)?Results.File(file,"image/jpeg"):Results.NotFound();
 }));
 app.MapGet("/api/client/design-photo/{id}",(string id,HttpContext c)=>store.Read<IResult>(d=>{
  if(d.Active==null||c.Request.Query["order"]!=d.Active.Id||d.Stage!="Review")return Results.NotFound();
  var design=d.Designs.Find(x=>x.Id==id);if(design==null)return Results.NotFound();
  var file=Studio.FileName(DemoCamera.Folder(root,d.Active.Id),design);return File.Exists(file)?Results.File(file,"image/jpeg"):Results.NotFound();
 }));
 app.MapGet("/api/client/delivery/{id}",(string id,HttpContext c)=>store.Read<IResult>(d=>{
  if(d.Active==null||c.Request.Query["order"]!=d.Active.Id||d.Stage!="Delivery"&&d.Stage!="Finishing")return Results.NotFound();
  var item=d.Checkout.Find(x=>x.DesignId==id);if(item==null)return Results.NotFound();
  var design=d.Designs.Find(x=>x.Id==id&&x.Revision==item.Revision);if(design==null)return Results.NotFound();
  var file=Studio.FileName(DemoCamera.Folder(root,d.Active.Id),design);
  return File.Exists(file)?Results.File(file,"image/jpeg",$"DeoTisBooth-{id}.jpg"):Results.NotFound();
 }));
 app.MapPost("/api/client/sample",async(HttpContext c)=>{
  await gate.WaitAsync();try{
   if(store.Read(d=>d.Active!=null))return Results.Conflict();
   using var ms=new MemoryStream();await c.Request.Body.CopyToAsync(ms);
   try{DemoCamera.SetSample(root,ms.ToArray());clientEvents.Pulse();return Results.Ok();}catch{return Results.BadRequest(new{error="Invalid JPG/PNG or dimensions"});}
  }finally{gate.Release();}
 });
 app.MapPost("/api/client/sample/reset",async()=>{
  await gate.WaitAsync();try{if(store.Read(d=>d.Active!=null))return Results.Conflict();File.Delete(Path.Combine(root,"sample.jpg"));clientEvents.Pulse();return Results.Ok();}finally{gate.Release();}
 });
 app.MapPost("/api/client/pair-secure",async(SecurePairRequest x)=>{
  if(!LanIdentity.TryAddress(x.Master,"https",out var uri)||!Rules.ValidRoomId(x.Room)||!LanIdentity.ValidCode(x.Code)||!LanIdentity.ValidFingerprint(x.Fingerprint))return Results.BadRequest();
  await gate.WaitAsync();try{
   var current=store.Read(d=>d);
   if(current.Active!=null||current.Key!=""&&current.Room!=x.Room)return Results.Conflict(new{error="Finish the active session before re-pairing the same room"});
   var address=uri.GetLeftPart(UriPartial.Authority);var pin=x.Fingerprint.ToUpperInvariant();
   SecurePairResult? result;
   try{
    using var pinned=LanIdentity.PinnedClient(pin);
    using var res=await pinned.PostAsJsonAsync(address+"/api/device/pair",new PairCodeRequest(x.Room,x.Code));
    if(!res.IsSuccessStatusCode)return Results.StatusCode((int)res.StatusCode);
    result=await res.Content.ReadFromJsonAsync<SecurePairResult>();
   }catch{return Results.StatusCode(503);}
   if(result==null||result.Room!=x.Room||result.Key.Length!=64)return Results.StatusCode(503);
   store.Write(d=>{d.Master=address;d.Room=x.Room;d.Key=result.Key;d.Fingerprint=pin;d.Theme=result.Theme;d.Error="";return true;});
   SetOnline(false);return Results.Ok();
  }finally{gate.Release();}
 });
 app.MapPost("/api/client/pair",async(PairRequest x)=>{
  // Pairing requires a device secret shown only in local Master Admin.
  if(!Uri.TryCreate(x.Master,UriKind.Absolute,out var uri)||uri.Scheme!="http"||uri.UserInfo!=""||uri.AbsolutePath!="/"||uri.Query!=""||uri.Fragment!=""||!Rules.ValidRoomId(x.Room)||x.Key.Length!=64)return Results.BadRequest();
  if(!IPAddress.TryParse(uri.Host,out var addr)||addr.AddressFamily!=System.Net.Sockets.AddressFamily.InterNetwork)return Results.BadRequest();
  var b=addr.GetAddressBytes();if(!(b[0]==10||b[0]==172&&b[1]>=16&&b[1]<=31||b[0]==192&&b[1]==168||b[0]==127))return Results.BadRequest();
  await gate.WaitAsync();try{
   if(store.Read(d=>d.Key!=""))return Results.Conflict(new{error="Already paired; reset local data manually when idle"});
   var candidate=new ClientData{Master=uri.GetLeftPart(UriPartial.Authority),Room=x.Room,Key=x.Key};
   var theme=await Remote<GuestTheme>(candidate,"heartbeat",HttpMethod.Post,new Heartbeat("Idle",0));if(theme==null)return Results.StatusCode(503);
   store.Write(d=>{d.Master=candidate.Master;d.Room=x.Room;d.Key=x.Key;d.Fingerprint="";d.Theme=theme;return true;});SetOnline(true);return Results.Ok();
  }finally{gate.Release();}
 });
 async Task<IResult> ReconcileCreating(ClientData d){
  if(d.Active is not {State:"Creating"} active)return Results.Conflict();
  HttpStatusCode? status=null;
  var o=await Remote<Order>(d,"orders",HttpMethod.Post,new OrderRequest(active.Id,active.Version,active.PackageId,active.Voucher,active.ExpectedPrice),code=>status=code);
  if(o!=null){store.Write(s=>{s.Active=o;s.Error="";return true;});return Results.Ok();}
  if(status==HttpStatusCode.Conflict||status==HttpStatusCode.BadRequest){
   store.Write(s=>{s.Active=null;s.Stage="Idle";s.Error="Refresh configuration or check active order at Master";return true;});
   return Results.Conflict(new{error="Refresh configuration or check active order at Master"});
  }
  return Results.StatusCode(503);
 }
 app.MapPost("/api/client/quote",async(QuoteRequest x)=>{
  var d=store.Read(s=>s);if(d.Key==""||!online||d.Active!=null)return Results.Conflict();HttpStatusCode? status=null;
  string detail="";var q=await Remote<PriceQuote>(d,"quote",HttpMethod.Post,x,code=>status=code,error=>detail=error);return q!=null?Results.Ok(q):Results.Json(new{error=detail!=""?detail:"Không lấy được giá. Kiểm tra kết nối Master."},statusCode:status is {} code?(int)code:503);
 });
 app.MapPost("/api/client/start",async(StartRequest x)=>{
  await gate.WaitAsync();try{
   var d=store.Read(d=>d);if(d.Key=="")return Results.Conflict();
   if(d.Active==null){
    if(!online)return Results.StatusCode(503);if(!d.Theme.Accepting)return Results.Conflict(new{error="Phòng đã khóa nhận khách"});
    var pack=Rules.Packages(d.Theme).FirstOrDefault(p=>p.Id==x.PackageId);if(pack==null)return Results.BadRequest();
    d=store.Write(s=>{s.Active=new Order{Id=Guid.NewGuid().ToString(),Room=s.Room,PackageId=pack.Id,Price=pack.Price,Voucher=x.Voucher??"",ExpectedPrice=x.ExpectedPrice,SlotCount=pack.Slots,IncludedPrints=pack.IncludedPrints,MaxDesigns=pack.MaxDesigns,Version=s.Theme.Version,Snapshot=s.Theme with{Price=pack.Price,Shots=pack.Shots},State="Creating"};Studio.Reset(s);s.Stage="Waiting";s.Error="";return s;});
   }
   if(d.Active!.State=="Creating")return await ReconcileCreating(d);

   return Results.Ok();
  }finally{gate.Release();}
 });
 app.MapPost("/api/client/frame",async(FrameRequest x)=>{
  if(!Studio.ValidFrame(x.Frame))return Results.BadRequest();
  await gate.WaitAsync();try{return store.Write<IResult>(d=>{
   if(d.Active?.State!="Authorized"||d.Stage!="Waiting")return Results.Conflict();
   if(!MasterModules.Options(d.Active.Snapshot).Frames.Contains(x.Frame))return Results.BadRequest();d.InitialFrame=x.Frame;return Results.Ok();
  });}finally{gate.Release();}
 });
 app.MapPost("/api/client/designs",async(DesignRequest x)=>{
  await gate.WaitAsync();try{return store.Write<IResult>(d=>{
   if(d.Active?.State!="Authorized"||d.Stage!="Review")return Results.Conflict();
   if(!Studio.ValidDesign(d,x))return Results.BadRequest();
   var old=x.Id==null?null:d.Designs.Find(s=>s.Id==x.Id);
   if(x.Id!=null&&(old==null||x.Revision!=old.Revision))return Results.Conflict();
   if(old==null&&d.Designs.Count>=d.Active.MaxDesigns)return Results.Conflict();
   var design=new Design(old?.Id??Guid.NewGuid().ToString("N"),x.Name.Trim(),x.Frame,x.Slots,x.Filters,(old?.Revision??0)+1);
   DemoCamera.RenderDesign(DemoCamera.Folder(root,d.Active.Id),design);
   if(old!=null)d.Designs[d.Designs.IndexOf(old)]=design;else d.Designs.Add(design);
   return Results.Ok(design);
  });}finally{gate.Release();}
 });
 app.MapPost("/api/client/designs/{id}/delete",async(string id)=>{
  await gate.WaitAsync();try{return store.Write<IResult>(d=>{
   if(d.Active?.State!="Authorized"||d.Stage!="Review"||d.Designs.Count<=1)return Results.Conflict();
   var design=d.Designs.Find(x=>x.Id==id);if(design==null)return Results.NotFound();
   d.Designs.Remove(design);return Results.Ok();
  });}finally{gate.Release();}
 });
 app.MapPost("/api/client/retake",async(RetakeRequest x)=>{
  await gate.WaitAsync();try{return store.Write<IResult>(d=>{
   if(d.Active?.State!="Authorized"||d.Stage!="Review"||d.RetakeUsed)return Results.Conflict();
   if(x.Photos==null||x.Photos.Length is <1 or >4||x.Photos.Distinct().Count()!=x.Photos.Length||x.Photos.Any(i=>i<1||i>d.Captured))return Results.BadRequest();
   d.RetakeTargets=x.Photos;d.RetakeDone=0;d.Stage="Retaking";CaptureFlow.Phase(d,"Prepare");return Results.Ok();
  });}finally{gate.Release();}
 });
 app.MapPost("/api/client/checkout",async(CheckoutRequest x)=>{
  await gate.WaitAsync();try{return store.Write<IResult>(d=>{
   if(d.Active?.State!="Authorized"||d.Stage!="Review")return Results.Conflict();
   if(x.Selections==null||x.Selections.Length==0||x.Selections.Length>d.Designs.Count||x.Selections.Any(s=>s==null||s.Copies<1||s.Copies>10)||x.Selections.Select(s=>s.DesignId).Distinct().Count()!=x.Selections.Length)return Results.BadRequest();
   if(x.Selections.Sum(s=>s.Copies)>d.Active.IncludedPrints)return Results.Conflict(new{error="Extra print payment not implemented in demo"});
   var list=new List<CheckoutItem>();
   foreach(var item in x.Selections){
    var design=d.Designs.Find(v=>v.Id==item.DesignId);if(design==null)return Results.BadRequest();
    if(!File.Exists(Studio.FileName(DemoCamera.Folder(root,d.Active.Id),design)))return Results.Conflict();
    list.Add(new(design.Id,design.Revision,item.Copies));
   }
   d.Checkout=list;PhotoShare.EnsureToken(d);d.Stage="Delivery";return Results.Ok();
  });}finally{gate.Release();}
 });
 app.MapPost("/api/client/capture",async()=>{
  await gate.WaitAsync();try{return store.Write<IResult>(d=>{
   if(d.Active?.State!="Authorized"||d.Stage!="Waiting"||!Studio.ValidFrame(d.InitialFrame))return Results.Conflict();
   d.Stage="Capturing";d.Captured=0;d.Error="";CaptureFlow.Phase(d,"Prepare");return Results.Ok();});}finally{gate.Release();}
 });
 app.MapPost("/api/client/finish",async()=>{
  await gate.WaitAsync();try{
   var d=store.Read(d=>d);if(d.Active==null||d.Stage!="Delivery"&&d.Stage!="Finishing")return Results.Conflict();
   store.Write(s=>{s.Stage="Finishing";return true;});var o=await Remote<Order>(d,"orders/"+d.Active.Id+"/complete",HttpMethod.Post);
   if(o?.State!="Completed")return Results.StatusCode(503);
   store.Write(s=>{Studio.Archive(s);s.Active=null;s.Stage="Idle";s.Error="";return true;});return Results.Ok();
  }finally{gate.Release();}
 });
 app.MapPost("/api/client/cancel",async()=>{
  await gate.WaitAsync();try{
   var d=store.Read(d=>d);if(d.Active==null||d.Active.State!="Pending"&&d.Active.State!="Expired"&&d.Active.State!="Cancelled")return Results.Conflict();
   var o=await Remote<Order>(d,"orders/"+d.Active.Id+"/cancel",HttpMethod.Post);if(o?.State!="Cancelled"&&o?.State!="Expired")return Results.Conflict();
   store.Write(s=>{s.Active=null;s.Stage="Idle";return true;});return Results.Ok();
  }finally{gate.Release();}
 });
 app.MapPost("/api/client/retry-capture",async()=>{
  await gate.WaitAsync();try{return store.Write<IResult>(d=>{if(d.Stage!="CaptureError"||d.Active?.State!="Authorized")return Results.Conflict();d.Stage=d.RetakeTargets.Length>0?"Retaking":"Capturing";d.Error="";CaptureFlow.Phase(d,"Prepare");return Results.Ok();});}finally{gate.Release();}
 });
 _=Task.Run(async()=>{
  while(!app.Lifetime.ApplicationStopping.IsCancellationRequested){
   await gate.WaitAsync();try{
    var d=store.Read(d=>d);
    if(d.Active is {} o&&o.State=="Authorized"){
     if(d.Stage=="Review"&&d.Designs.Count==0){
      try{store.Write(x=>{Studio.EnsureDefault(x,DemoCamera.Folder(root,o.Id));return true;});}
      catch(Exception ex){store.Write(x=>{x.Stage="CaptureError";x.Error=ex.Message;return true;});}
     }
     if(CaptureFlow.Running(d)&&DateTimeOffset.UtcNow>=d.NextCapture){
      try{
       var folder=DemoCamera.Folder(root,o.Id);bool retaking=d.Stage=="Retaking";
       if(d.CapturePhase=="Prepare"||d.CapturePhase==""){
        store.Write(x=>{CaptureFlow.Phase(x,CaptureFlow.More(x)?"Countdown":"After");return true;});
       }else if(d.CapturePhase=="Countdown"&&CaptureFlow.More(d)){
        var next=d.Captured+1;var path=Path.Combine(folder,$"photo-{next}.jpg");
        if(!File.Exists(path))DemoCamera.Frame(root,folder,next);
        store.Write(x=>{x.Captured=next;if(retaking){x.Retakes.Add(new(x.RetakeTargets[x.RetakeDone],next));x.RetakeDone++;}PhotoShare.EnsureToken(x);if(!CaptureFlow.More(x))Operations.QueueCapture(x,retaking);CaptureFlow.Phase(x,"After");return true;});
       }else if(CaptureFlow.More(d)){
        store.Write(x=>{CaptureFlow.Phase(x,"Countdown");return true;});
       }else{
        store.Write(x=>{Studio.EnsureDefault(x,folder);if(retaking){x.RetakeUsed=true;x.RetakeTargets=[];x.RetakeDone=0;}x.CapturePhase="";x.Stage="Review";return true;});
       }
      }catch(Exception ex){store.Write(x=>{x.Stage="CaptureError";x.Error=ex.Message;return true;});}
     }
    }
   }catch(Exception ex){Console.Error.WriteLine(ex.Message);}finally{gate.Release();}
   await Task.Delay(200);
  }
 });
 _=Task.Run(async()=>{
  while(!app.Lifetime.ApplicationStopping.IsCancellationRequested){
   await gate.WaitAsync();try{
    var d=store.Read(d=>d);if(d.Key!=""){
     var batch=d.PendingCaptureNotices.Take(50).ToArray();
     var theme=await Remote<GuestTheme>(d,"heartbeat",HttpMethod.Post,new Heartbeat(d.Stage,d.Theme.Version,d.Active?.Id,d.Captured,batch));SetOnline(theme!=null);
     if(theme!=null&&batch.Length>0)store.Write(s=>{s.PendingCaptureNotices.RemoveAll(n=>batch.Contains(n));return true;});
     if(theme!=null&&d.Stage=="Idle"&&theme.Version!=d.Theme.Version)store.Write(s=>{s.Theme=theme;return true;});
     if(theme!=null&&d.Active?.State=="Creating"){await ReconcileCreating(d);d=store.Read(s=>s);}
     if(theme!=null&&d.Active is {} active&&active.State=="Pending"){var o=await Remote<Order>(d,"orders/"+active.Id,HttpMethod.Get);if(o!=null)store.Write(s=>{s.Active=o;return true;});}
     if(theme!=null&&d.Active is {} final&&d.Stage=="Finishing"){var o=await Remote<Order>(d,"orders/"+final.Id+"/complete",HttpMethod.Post);if(o?.State=="Completed")store.Write(s=>{Studio.Archive(s);s.Active=null;s.Stage="Idle";s.Error="";return true;});}
    }
   }catch(Exception e){Console.Error.WriteLine(e.Message);}finally{gate.Release();}
   await syncWake.WaitAsync(TimeSpan.FromSeconds(5),app.Lifetime.ApplicationStopping);
  }
 });
 // Completed session media is retried independently of the capture/UI gate.
 _=Task.Run(async()=>{
  var stop=app.Lifetime.ApplicationStopping;var cursor=0;
  while(!stop.IsCancellationRequested){
   try{var d=store.Read(s=>s);var pending=d.CompletedSessions.Where(s=>!d.SyncedMediaOrders.Contains(s.OrderId)).ToArray();
    if(d.Key!=""&&online&&pending.Length>0){var session=pending[cursor%pending.Length];cursor=(cursor+1)%1000000;if(await MediaSync.Send(d,session,root,stop))store.Write(s=>{if(!s.SyncedMediaOrders.Contains(session.OrderId))s.SyncedMediaOrders.Add(session.OrderId);return true;});}
    await Task.Delay(2000,stop);
   }catch(OperationCanceledException)when(stop.IsCancellationRequested){break;}catch(Exception e){Console.Error.WriteLine("Media sync: "+e.GetType().Name);await Task.Delay(2000,stop);}
  }
 });
 // Persistent Master -> Client invalidation stream. Device authentication and
 // pinned HTTPS are the same as existing request/response endpoints.
 _=Task.Run(async()=>{
  var stop=app.Lifetime.ApplicationStopping;
  while(!stop.IsCancellationRequested){
   var d=store.Read(s=>s);
   if(d.Key!=""){
    try{
     var identity=ChangePulse.Identity(d);
     using var transport=d.Master.StartsWith("https://",StringComparison.OrdinalIgnoreCase)?LanIdentity.PinnedClient(d.Fingerprint):new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false}){Timeout=TimeSpan.FromSeconds(4)};
     using var req=new HttpRequestMessage(HttpMethod.Get,d.Master.TrimEnd('/')+"/api/device/events");
     req.Headers.Add("X-Room",d.Room);req.Headers.Add("X-Device-Key",d.Key);
     using var response=await transport.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,stop);
     if(response.IsSuccessStatusCode){
      using var reader=new StreamReader(await response.Content.ReadAsStreamAsync(stop));
      while(!stop.IsCancellationRequested){
       using var deadline=CancellationTokenSource.CreateLinkedTokenSource(stop);deadline.CancelAfter(TimeSpan.FromSeconds(8));
       var line=await reader.ReadLineAsync(deadline.Token);
       if(line==null||store.Read(ChangePulse.Identity)!=identity)break;
       if(line=="data: changed"){ChangePulse.Wake(syncWake);clientEvents.Pulse();}
      }
     }
    }catch(OperationCanceledException)when(stop.IsCancellationRequested){break;}catch{}
    ChangePulse.Wake(syncWake);
   }
   try{await Task.Delay(1000,stop);}catch(OperationCanceledException){break;}
  }
 });
}
app.Lifetime.ApplicationStarted.Register(()=>{
 Console.WriteLine($"DeoTisBooth {mode}: http://127.0.0.1:{port}");
 if(Environment.GetEnvironmentVariable("DEOTIS_NO_BROWSER")!="1"&&OperatingSystem.IsWindows())
 try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo($"http://127.0.0.1:{port}"){UseShellExecute=true});}catch{}
});
app.Run();
