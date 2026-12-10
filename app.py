import tkinter as tk
from tkinter import ttk, filedialog, messagebox
from pathlib import Path
from PIL import Image, ImageTk, ImageOps
import threading, time, os, sys, subprocess, json
from concurrent.futures import ThreadPoolExecutor
from engine import LAYOUTS, demo_frame, save_session, compose

BG='#111318'; PANEL='#1b1e25'; FG='#f4f4f5'; MUTED='#a0a5b1'; ACC='#a5efc0'
ROOT=Path.home()/'DeoTisBooth'; ROOT.mkdir(exist_ok=True)
class Camera:
    def __init__(self): self.lock=threading.Lock(); self.frame=None; self.status='Disconnected'; self.stop=threading.Event(); self.thread=None
    def open(self,index):
        if self.thread and self.thread.is_alive(): return False
        self.stop.clear(); self.frame=None; self.status='Connecting'; self.thread=threading.Thread(target=self.loop,args=(index,),daemon=True); self.thread.start(); return True
    def loop(self,index):
        cap=None
        try:
            import cv2
            cap=cv2.VideoCapture(index,cv2.CAP_DSHOW) if os.name=='nt' else cv2.VideoCapture(index)
            if not cap.isOpened(): raise RuntimeError('Camera unavailable')
            cap.set(cv2.CAP_PROP_FRAME_WIDTH,1920); cap.set(cv2.CAP_PROP_FRAME_HEIGHT,1080)
            while not self.stop.is_set():
                ok,frame=cap.read()
                if not ok: raise RuntimeError('Camera disconnected')
                img=Image.fromarray(cv2.cvtColor(frame,cv2.COLOR_BGR2RGB))
                with self.lock: self.frame=img; self.status='Connected'
                time.sleep(.012)
        except Exception as e:
            with self.lock: self.status=str(e); self.frame=None
        finally:
            if cap is not None: cap.release()
    def get(self):
        with self.lock: return self.frame.copy() if self.frame is not None and self.status=='Connected' else None
    def close(self):
        self.stop.set()
        with self.lock: self.frame=None; self.status='Disconnected'

class App(tk.Tk):
    def __init__(self):
        super().__init__(); self.title('DeoTisBooth / 0.1'); self.geometry('1280x800'); self.minsize(940,630); self.configure(bg=BG)
        self.camera=Camera(); self.pool=ThreadPoolExecutor(max_workers=1); self.busy=False; self.token=0; self.photos=[]; self.result=None; self.page='Capture'; self.overlay=None; self.future=None; self.preview_image=None; self.full=False
        self.event=tk.StringVar(value='My Event'); self.title_text=tk.StringVar(value='MAKE A MEMORY'); self.layout=tk.StringVar(value='Collage 4x6'); self.source=tk.StringVar(value='Demo'); self.index=tk.IntVar(value=0); self.seconds=tk.IntVar(value=3); self.color=tk.StringVar(value='#ffffff'); self.note=tk.StringVar(value='Ready'); self.count=tk.StringVar(value=''); self.status=tk.StringVar(value='Demo mode'); self.gallery_paths=[]
        self.load_settings(); self.setup(); self.show('Capture'); self.after(90,self.tick); self.protocol('WM_DELETE_WINDOW',self.quit_app); self.bind('<Escape>',self.escape); self.bind('<space>',self.key_capture); self.bind('<F11>',lambda e:self.toggle_full())
    def load_settings(self):
        try:
            data=json.loads((ROOT/'settings.json').read_text(encoding='utf-8'))
            for k in ('event','title_text','layout','source','index','seconds','color'):
                if k in data: getattr(self,k).set(data[k])
            if self.layout.get() not in LAYOUTS:self.layout.set('Collage 4x6')
            self.source.set('Demo') # explicit consent before opening camera
            if data.get('overlay') and Path(data['overlay']).is_file(): self.overlay=data['overlay']
        except (OSError,ValueError,tk.TclError):pass
    def save_settings(self):
        data={k:getattr(self,k).get() for k in ('event','title_text','layout','source','index','seconds','color')}; data['overlay']=self.overlay
        (ROOT/'settings.json').write_text(json.dumps(data,ensure_ascii=False,indent=2),encoding='utf-8')
    def label(self,p,text='',size=12,fg=FG,**kw): return tk.Label(p,text=text,bg=p.cget('bg'),fg=fg,font=('Segoe UI',size),**kw)
    def button(self,p,text,cmd,accent=False):return tk.Button(p,text=text,command=cmd,bg=ACC if accent else '#292d36',fg='#101713' if accent else FG,activebackground='#d1fbe0' if accent else '#3a404a',activeforeground='#101713' if accent else FG,relief='flat',bd=0,padx=16,pady=10,font=('Segoe UI',11,'bold'),cursor='hand2')
    def setup(self):
        style=ttk.Style(self); style.theme_use('clam'); style.configure('TCombobox',fieldbackground='#292d36',background='#292d36',foreground=FG,arrowcolor=FG); style.map('TCombobox',fieldbackground=[('readonly','#292d36')],foreground=[('readonly',FG)])
        top=tk.Frame(self,bg=BG); top.pack(fill='x',padx=24,pady=(18,12)); self.label(top,'DEOTIS / BOOTH',20).pack(side='left'); self.label(top,'  0.1  •  OFFLINE',10,MUTED).pack(side='left'); self.label(top,fg=ACC,textvariable=self.status).pack(side='right')
        self.shell=tk.Frame(self,bg=BG); self.shell.pack(fill='both',expand=True,padx=24,pady=(0,12)); self.nav=tk.Frame(self.shell,bg=PANEL,width=185); self.nav.pack(side='left',fill='y'); self.nav.pack_propagate(False)
        self.label(self.nav,'WORKSPACE',10,MUTED).pack(anchor='w',padx=16,pady=(24,10)); self.nav_buttons={}
        for page in ['Capture','Event setup','Print layout','Gallery','Settings']:
            b=self.button(self.nav,page,lambda p=page:self.show(p)); b.pack(fill='x',padx=10,pady=4); self.nav_buttons[page]=b
        self.button(self.nav,'Fullscreen  F11',self.toggle_full).pack(side='bottom',fill='x',padx=10,pady=14)
        self.main=tk.Frame(self.shell,bg=BG); self.main.pack(side='left',fill='both',expand=True,padx=(16,0)); footer=tk.Frame(self,bg=BG); footer.pack(fill='x',padx=24,pady=(0,10)); self.label(footer,textvariable=self.note,fg=MUTED).pack(side='left'); self.label(footer,'LOCAL STORAGE  /  300 DPI',10,MUTED).pack(side='right')
    def show(self,page):
        if self.busy: self.note.set('Finish or cancel the active session first'); return
        self.page=page
        for b in self.nav_buttons.values():b.configure(bg='#292d36',fg=FG)
        self.nav_buttons[page].configure(bg=ACC,fg='#101713')
        for w in self.main.winfo_children():w.destroy()
        self.preview=None; self.label(self.main,page,24).pack(anchor='w',pady=(0,12))
        getattr(self,{'Capture':'capture_page','Event setup':'event_page','Print layout':'layout_page','Gallery':'gallery_page','Settings':'settings_page'}[page])()
    def field(self,p,name,var,values=None):
        row=tk.Frame(p,bg=PANEL); row.pack(fill='x',padx=20,pady=8); self.label(row,name,11,MUTED).pack(anchor='w');
        if values: w=ttk.Combobox(row,textvariable=var,values=values,state='readonly',font=('Segoe UI',12))
        else:w=tk.Entry(row,textvariable=var,bg='#292d36',fg=FG,insertbackground=FG,relief='flat',font=('Segoe UI',13))
        w.pack(fill='x',ipady=6); return w
    def section(self):
        p=tk.Frame(self.main,bg=PANEL); p.pack(fill='both',expand=True); return p
    def capture_page(self):
        p=self.section(); self.preview=tk.Label(p,bg='#0a0b0f',fg=FG); self.preview.pack(fill='both',expand=True,padx=12,pady=12)
        self.counter=self.label(p,fg=ACC,size=26,textvariable=self.count); self.counter.pack()
        bar=tk.Frame(p,bg=PANEL);bar.pack(fill='x',padx=12,pady=12)
        self.button(bar,'START SESSION  /  SPACE',self.start,True).pack(side='left');self.button(bar,'Cancel',self.cancel).pack(side='left',padx=6);self.button(bar,'New session',self.reset).pack(side='left');self.button(bar,'Print / open',self.print_result).pack(side='right'); self.button(bar,'Import DSLR photos',self.import_photos).pack(side='right',padx=6)
    def event_page(self):
        p=self.section();self.field(p,'Event name',self.event);self.field(p,'Caption on print',self.title_text);self.field(p,'Countdown seconds (1–15)',self.seconds);self.button(p,'Save event',self.persist,True).pack(anchor='w',padx=20,pady=20)
    def layout_page(self):
        p=self.section(); side=tk.Frame(p,bg=PANEL,width=300);side.pack(side='left',fill='y');side.pack_propagate(False);self.field(side,'Print format',self.layout,list(LAYOUTS)); self.field(side,'Background color (#RRGGBB)',self.color);self.button(side,'Choose PNG overlay',self.choose_overlay).pack(fill='x',padx=20,pady=7);self.button(side,'Remove overlay',self.clear_overlay).pack(fill='x',padx=20,pady=7);self.button(side,'Refresh preview',self.layout_preview,True).pack(fill='x',padx=20,pady=7);self.button(side,'Save settings',self.persist).pack(fill='x',padx=20,pady=7)
        self.preview=tk.Label(p,bg='#0a0b0f');self.preview.pack(side='left',fill='both',expand=True,padx=12,pady=12);self.after(100,self.layout_preview)
    def layout_preview(self):
        if self.page!='Print layout':return
        try:self.display(compose([demo_frame(i) for i in range(LAYOUTS[self.layout.get()][2])],self.layout.get(),self.title_text.get(),self.color.get(),overlay=self.overlay))
        except Exception as e:self.note.set(str(e))
    def choose_overlay(self):
        f=filedialog.askopenfilename(filetypes=[('PNG overlay','*.png')]);
        if f:self.overlay=f;self.layout_preview()
    def clear_overlay(self):self.overlay=None;self.layout_preview()
    def gallery_page(self):
        p=self.section();self.gallery_paths=sorted(ROOT.glob('event_*/*/print.jpg'),key=lambda x:x.stat().st_mtime,reverse=True); self.listbox=tk.Listbox(p,bg='#292d36',fg=FG,selectbackground='#465a50',font=('Segoe UI',11),width=38);self.listbox.pack(side='left',fill='y',padx=12,pady=12)
        for f in self.gallery_paths:self.listbox.insert('end',f.parent.parent.name[6:]+' / '+f.parent.name[:15])
        self.listbox.bind('<<ListboxSelect>>',self.select_gallery);right=tk.Frame(p,bg=PANEL);right.pack(side='left',fill='both',expand=True);self.preview=tk.Label(right,bg='#0a0b0f');self.preview.pack(fill='both',expand=True,padx=12,pady=12);self.button(right,'Open storage folder',lambda:self.open_path(ROOT)).pack(side='left',padx=12,pady=12);self.button(right,'Print / open',self.print_result).pack(side='right',padx=12,pady=12)
    def select_gallery(self,e):
        if self.listbox.curselection():self.result=self.gallery_paths[self.listbox.curselection()[0]];self.display(Image.open(self.result))
    def settings_page(self):
        p=self.section();self.field(p,'Camera source',self.source,['Demo','Webcam / UVC']);self.field(p,'Camera index',self.index);self.button(p,'Apply camera',self.connect,True).pack(anchor='w',padx=20,pady=12);self.button(p,'Disconnect camera',self.disconnect).pack(anchor='w',padx=20,pady=6);self.label(p,'DSLR tethered files can be imported from Capture. Native USB SDK not included.',11,MUTED).pack(anchor='w',padx=20,pady=18)
    def connect(self):
        try:
            if self.source.get()=='Demo':self.camera.close();self.note.set('Demo mode');return
            if self.camera.open(self.index.get()):self.note.set('Opening camera…')
            else:self.note.set('Disconnect camera and retry after the device closes')
        except Exception as e:self.note.set(str(e))
    def disconnect(self):self.camera.close();self.source.set('Demo');self.note.set('Camera disconnected')
    def persist(self):
        try:self.save_settings();self.note.set('Settings saved')
        except Exception as e:self.note.set(str(e))
    def display(self,im):
        if self.preview is None or not self.preview.winfo_exists():return
        w=max(100,self.preview.winfo_width()-6);h=max(100,self.preview.winfo_height()-6)
        # Keep widget requested size fixed; avoid image-driven geometry growth.
        fit=ImageOps.contain(im,(w,h));self.preview_image=ImageTk.PhotoImage(fit);self.preview.configure(image=self.preview_image)
    def tick(self):
        self.status.set('Demo mode' if self.source.get()=='Demo' else self.camera.status)
        if self.page=='Capture' and self.result is None and self.future is None:
            frame=demo_frame(len(self.photos)) if self.source.get()=='Demo' else self.camera.get()
            if frame is not None:self.display(frame)
            elif self.preview is not None:self.preview.configure(image='',text='No camera feed')
        self.after(90,self.tick)
    def key_capture(self,e):
        if self.page=='Capture' and not self.busy:self.start();return 'break'
    def toggle_full(self):self.full=not self.full;self.attributes('-fullscreen',self.full)
    def escape(self,e):
        if self.busy:self.cancel()
        elif self.full:self.toggle_full()
    def start(self):
        if self.busy:return
        try:
            seconds=self.seconds.get();assert 1<=seconds<=15,'Countdown must be 1–15 seconds'
            if self.source.get()!='Demo' and self.camera.get() is None:raise ValueError('Connect camera in Settings first')
            self.config_snapshot=(self.event.get(),self.layout.get(),self.title_text.get(),self.color.get(),self.overlay,self.source.get());self.total=LAYOUTS[self.layout.get()][2];self.delay=seconds
        except Exception as e:self.note.set(str(e));return
        self.reset();self.busy=True;self.token+=1;self.countdown(self.delay,self.token)
    def countdown(self,n,token):
        if token!=self.token or not self.busy:return
        if n>0:self.count.set(f'{n}   /   PHOTO {len(self.photos)+1} OF {self.total}');self.after(1000,lambda:self.countdown(n-1,token));return
        frame=demo_frame(len(self.photos)) if self.config_snapshot[-1]=='Demo' else self.camera.get()
        if frame is None:self.cancel();self.note.set('Camera disconnected — session cancelled');return
        self.photos.append(frame);self.count.set('CAPTURED');
        if len(self.photos)<self.total:self.after(500,lambda:self.countdown(self.delay,token))
        else:self.render()
    def render(self):
        event,layout,title,color,overlay,source=self.config_snapshot; self.count.set('PROCESSING');self.future=self.pool.submit(save_session,ROOT,event,list(self.photos),layout,title,color,overlay,source);self.after(100,self.check_render)
    def check_render(self):
        if not self.future.done():self.after(100,self.check_render);return
        try:self.result=self.future.result();self.display(Image.open(self.result));self.count.set('READY');self.note.set(f'Saved: {self.result.name}  /  {self.result.parent.name}')
        except Exception as e:self.count.set('ERROR');self.note.set(str(e))
        finally:self.future=None;self.busy=False
    def import_photos(self):
        if self.busy:return
        files=filedialog.askopenfilenames(filetypes=[('Images','*.jpg *.jpeg *.png *.tif *.tiff')]);
        if not files:return
        try:
            n=LAYOUTS[self.layout.get()][2]
            if len(files)!=n:raise ValueError(f'Select exactly {n} photos for this layout')
            self.reset();self.photos=[ImageOps.exif_transpose(Image.open(f)).convert('RGB') for f in files];self.config_snapshot=(self.event.get(),self.layout.get(),self.title_text.get(),self.color.get(),self.overlay,'Imported DSLR files');self.busy=True;self.render()
        except Exception as e:self.note.set(str(e))
    def cancel(self):
        if self.future is not None:self.note.set('Finishing local save; cannot cancel now');return
        self.token+=1;self.busy=False;self.photos=[];self.count.set('');self.note.set('Session cancelled')
    def reset(self):
        if self.busy:return
        self.result=None;self.photos=[];self.count.set('');self.note.set('Ready')
    def open_path(self,path):
        try:
            if os.name=='nt':os.startfile(str(path))
            elif sys.platform=='darwin':subprocess.Popen(['open',str(path)])
            else:subprocess.Popen(['xdg-open',str(path)])
        except Exception as e:self.note.set(str(e))
    def print_result(self):
        if self.result is None:self.note.set('Capture or select a photo first');return
        # Explicitly open image in system viewer, not a silent or unverified print.
        self.open_path(self.result);self.note.set('Opened image — use system print dialog (Ctrl+P)')
    def quit_app(self):
        if self.future is not None:self.note.set('Finish saving before closing');return
        self.camera.close();self.pool.shutdown(wait=False,cancel_futures=True);self.destroy()
if __name__=='__main__':App().mainloop()
