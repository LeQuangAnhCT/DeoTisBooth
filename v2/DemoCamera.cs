using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
namespace DeoTis;
// Windows demo source, no real camera dependency.
public static class DemoCamera
{
 public static string Folder(string root,string id){
  if(!Guid.TryParse(id,out var g))throw new InvalidDataException("Invalid session");
  var p=Path.Combine(root,"sessions",g.ToString());Directory.CreateDirectory(p);return p;
 }
 static void Save(Bitmap b,string file){var tmp=file+".tmp";b.Save(tmp,ImageFormat.Jpeg);File.Move(tmp,file,true);}
 static void Cover(Graphics g,Image im,Rectangle dest){
  var scale=Math.Max((double)dest.Width/im.Width,(double)dest.Height/im.Height);
  int w=(int)(dest.Width/scale),h=(int)(dest.Height/scale);
  g.DrawImage(im,dest,new Rectangle((im.Width-w)/2,(im.Height-h)/2,w,h),GraphicsUnit.Pixel);
 }
 public static void SetSample(string root,byte[] data){
  if(data.Length>2_000_000)throw new InvalidDataException("2 MB limit");
  using var stream=new MemoryStream(data);using var src=Image.FromStream(stream,true,true);
  if(src.Width>4096||src.Height>4096||src.Width<1||src.Height<1)throw new InvalidDataException("Invalid dimensions");
  using var b=new Bitmap(960,640);using var g=Graphics.FromImage(b);Cover(g,src,new Rectangle(0,0,960,640));Save(b,Path.Combine(root,"sample.jpg"));
 }
 public static void Frame(string root,string folder,int index){
  using var b=new Bitmap(960,640);using var g=Graphics.FromImage(b);
  g.SmoothingMode=SmoothingMode.AntiAlias;
  var sample=Path.Combine(root,"sample.jpg");
  if(File.Exists(sample)){using var src=Image.FromFile(sample);Cover(g,src,new Rectangle(0,0,960,640));}
  else{
   using var sky=new LinearGradientBrush(new Rectangle(0,0,960,640),Color.FromArgb(245,224,190),Color.FromArgb(149,174,170),35f);g.FillRectangle(sky,0,0,960,640);
   using var sun=new SolidBrush(Color.FromArgb(255,244,207));g.FillEllipse(sun,650-index*40,60,140,140);
   using var hills=new SolidBrush(Color.FromArgb(105,133,122));g.FillPolygon(hills,new Point[]{new Point(0,450),new Point(220,210),new Point(480,460),new Point(710,220),new Point(960,420),new Point(960,640),new Point(0,640)});
   using var front=new SolidBrush(Color.FromArgb(72,101,94));g.FillPolygon(front,new Point[]{new Point(0,510),new Point(300,400),new Point(620,520),new Point(960,370),new Point(960,640),new Point(0,640)});
  }
  using var font=new Font("Segoe UI",21,FontStyle.Bold);using var white=new SolidBrush(Color.White);using var shade=new SolidBrush(Color.FromArgb(170,0,0,0));g.FillRectangle(shade,0,580,960,60);g.DrawString($"DEOTIS / DEMO CAMERA / {index}",font,white,18,590);
  Save(b,Path.Combine(folder,$"photo-{index}.jpg"));
 }
 public static void RenderDesign(string folder,Design design){
  using var b=new Bitmap(1200,1800);b.SetResolution(300,300);using var g=Graphics.FromImage(b);
  bool dark=design.Frame=="noir";
  g.Clear(dark?Color.FromArgb(28,28,28):design.Frame=="ivory"?Color.FromArgb(246,235,214):Color.White);
  g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.SmoothingMode=SmoothingMode.AntiAlias;
  int h=1500/design.Slots.Length;
  for(int i=0;i<design.Slots.Length;i++){
   using var im=Image.FromFile(Path.Combine(folder,$"photo-{design.Slots[i]}.jpg"));
   var dest=new Rectangle(60,55+i*h,1080,h-20);
   var scale=Math.Max((double)dest.Width/im.Width,(double)dest.Height/im.Height);
   int w=(int)(dest.Width/scale),hh=(int)(dest.Height/scale);
   using var attributes=new ImageAttributes();
   if(design.Filters[i]!="original"){
    float[][] matrix=design.Filters[i] switch{
     "mono"=>new float[][]{[.30f,.30f,.30f,0,0],[.59f,.59f,.59f,0,0],[.11f,.11f,.11f,0,0],[0,0,0,1,0],[0,0,0,0,1]},
     "warm"=>new float[][]{[1.10f,0,0,0,0],[0,1.02f,0,0,0],[0,0,.85f,0,0],[0,0,0,1,0],[.02f,.01f,0,0,1]},
     _=>new float[][]{[.87f,0,0,0,0],[0,1.02f,0,0,0],[0,0,1.12f,0,0],[0,0,0,1,0],[0,0,.015f,0,1]}
    };
    attributes.SetColorMatrix(new ColorMatrix(matrix));
   }
   g.DrawImage(im,dest,(im.Width-w)/2,(im.Height-hh)/2,w,hh,GraphicsUnit.Pixel,attributes);
  }
  using var font=new Font("Georgia",44,FontStyle.Regular,GraphicsUnit.Pixel);
  using var ink=new SolidBrush(dark?Color.FromArgb(231,211,166):Color.FromArgb(150,115,53));
  g.DrawString("DEOTISBOOTH / DEMO",font,ink,60,1600);
  Save(b,Studio.FileName(folder,design));
 }
 public static void Compose(string folder,int count){
  using var b=new Bitmap(1200,1800);b.SetResolution(300,300);using var g=Graphics.FromImage(b);g.Clear(Color.White);g.InterpolationMode=InterpolationMode.HighQualityBicubic;
  int h=1550/count;
  for(int i=1;i<=count;i++){using var im=Image.FromFile(Path.Combine(folder,$"photo-{i}.jpg"));Cover(g,im,new Rectangle(50,40+(i-1)*h,1100,h-18));}
  using var font=new Font("Georgia",44,FontStyle.Regular,GraphicsUnit.Pixel);using var gold=new SolidBrush(Color.FromArgb(150,115,53));g.DrawString("DEOTISBOOTH / DEMO",font,gold,50,1640);
  Save(b,Path.Combine(folder,"print.jpg"));
 }
}
