"""Independent desktop controls. No physiological overlay is added to Unity."""
import sys
sys.dont_write_bytecode=True
from pathlib import Path
import os
import queue
import select
import threading
import time
import uuid
from collections import deque
from datetime import datetime
import tkinter as tk
from tkinter import ttk
from vernier_usb import VernierBridge
from export_recording import export_recording,label

ROOT=Path('D:/Codexput/SereneNightResponses/ManualRecordings')

class RecorderWindow:
    def __init__(self,root):
        self.root=root;root.title('Vernier 呼吸记录 — 独立采集窗口');root.geometry('1120x690')
        self.messages=queue.Queue();self.commands=queue.Queue();self.bridge=None
        self.thread=None;self.stop_flag=threading.Event();self.closing=False
        self.points=deque(maxlen=1200);self.markers=deque(maxlen=100);self.clocks=deque(maxlen=40)
        self.folder=None;self.start_pc=0;self.stop_pc=None
        header=ttk.Frame(root,padding=16);header.pack(fill='x')
        ttk.Label(header,text='手动呼吸记录',font=('Microsoft YaHei',20)).pack(anchor='w')
        ttk.Label(header,text='从“开始记录”持续到“结束并导出”；问卷弹出、填写和提交都不会自动停采。').pack(anchor='w',pady=6)
        options=ttk.Frame(header);options.pack(fill='x',pady=8)
        ttk.Label(options,text='Unity 地址：').pack(side='left')
        self.target=tk.StringVar(value='127.0.0.1');self.target_entry=ttk.Entry(options,textvariable=self.target,width=22);self.target_entry.pack(side='left')
        self.start_button=ttk.Button(options,text='开始记录',command=self.start);self.start_button.pack(side='left',padx=12)
        self.stop_button=ttk.Button(options,text='结束并导出',command=self.stop,state='disabled');self.stop_button.pack(side='left')
        ttk.Label(options,text='手动事件：').pack(side='left',padx=(20,0))
        self.mark_text=tk.StringVar(value='自定义事件');ttk.Entry(options,textvariable=self.mark_text,width=22).pack(side='left')
        self.mark_button=ttk.Button(options,text='添加标记',command=self.mark,state='disabled');self.mark_button.pack(side='left',padx=8)
        self.status=tk.StringVar(value='未记录。请连接 USB 呼吸带；建议先开始记录，再启动 Unity 实验。')
        ttk.Label(header,textvariable=self.status,wraplength=1050).pack(anchor='w',pady=6)
        self.details=tk.StringVar(value='')
        ttk.Label(header,textvariable=self.details).pack(anchor='w')
        self.canvas=tk.Canvas(root,bg='white',highlightthickness=1,highlightbackground='#cbd5df');self.canvas.pack(fill='both',expand=True,padx=16,pady=8)
        bottom=ttk.Frame(root,padding=16);bottom.pack(fill='x')
        self.path_text=tk.StringVar(value=str(ROOT));ttk.Label(bottom,textvariable=self.path_text,wraplength=950).pack(side='left')
        ttk.Button(bottom,text='打开导出文件夹',command=self.open_folder).pack(side='right')
        root.protocol('WM_DELETE_WINDOW',self.close)
        root.after(100,self.tick)

    def start(self):
        if self.thread and self.thread.is_alive():return
        self.points.clear();self.markers.clear();self.clocks.clear();self.stop_flag.clear();self.stop_pc=None
        while not self.commands.empty():self.commands.get_nowait()
        self.start_pc=time.perf_counter()
        self.folder=ROOT/(datetime.now().strftime('%Y%m%d_%H%M%S_')+uuid.uuid4().hex[:8])
        self.folder.mkdir(parents=True)
        self.path_text.set(str(self.folder));self.status.set('正在连接 GDX-RB USB 呼吸带…')
        self.start_button.configure(state='disabled');self.target_entry.configure(state='disabled')
        self.stop_button.configure(state='normal');self.mark_button.configure(state='normal')
        target=self.target.get().strip()
        self.thread=threading.Thread(target=self.record,args=(target,),daemon=True);self.thread.start()

    def record(self,target):
        bridge=None;error=None
        try:
            bridge=VernierBridge(target,str(self.folder));self.bridge=bridge
            base_write=bridge.write_log;base_forward=bridge.forward_sample;base_service=bridge.service_network
            def write(record):
                base_write(record)
                if record.get('kind') in ('clock_exchange','unity_event','manual_event'):
                    self.messages.put(('event',record))
            def forward(value,unit,device,pc_time,basis,received):
                base_forward(value,unit,device,pc_time,basis,received)
                self.messages.put(('sample',(received,value)))
            def service(now):
                base_service(now)
                while True:
                    try:at,name=self.commands.get_nowait()
                    except queue.Empty:break
                    write(dict(kind='manual_event',event=name,pc_seconds=at))
            bridge.write_log=write;bridge.forward_sample=forward;bridge.service_network=service
            write(dict(kind='manual_event',event='manual_record_start',pc_seconds=self.start_pc))
            if self.stop_flag.is_set():bridge.stop_event.set()
            self.messages.put(('connected',None))
            bridge.run()
            # Keep servicing event acknowledgements briefly after the user's stop request.
            bridge.worker.join(2)
            until=time.perf_counter()+.6
            while time.perf_counter()<until:
                bridge.service_network(time.perf_counter())
                ready,_,_=select.select([bridge.network],[],[],.03)
                if ready:bridge.receive_network()
        except Exception as exc:
            error=str(exc)
        finally:
            stop_at=self.stop_pc or time.perf_counter()
            if bridge:
                try:
                    bridge.write_log(dict(kind='manual_event',event='manual_record_stop',pc_seconds=stop_at))
                    bridge.close()
                except Exception as exc:error=error or str(exc)
            self.bridge=None
            try:
                result=export_recording(self.folder,self.start_pc,stop_at,error)
                self.messages.put(('done',result))
            except Exception as exc:
                self.messages.put(('export_error',str(exc)))

    def stop(self):
        if self.stop_flag.is_set():return
        self.stop_pc=time.perf_counter();self.stop_flag.set()
        if self.bridge:self.bridge.stop_event.set()
        self.stop_button.configure(state='disabled');self.mark_button.configure(state='disabled')
        self.status.set('正在结束记录并导出原始数据、事件表和曲线，请稍候…')

    def mark(self):
        name=self.mark_text.get().strip()
        if name:self.commands.put((time.perf_counter(),name))

    def tick(self):
        for _ in range(500):
            try:kind,data=self.messages.get_nowait()
            except queue.Empty:break
            if kind=='sample':self.points.append(data)
            elif kind=='connected':self.status.set('记录中。问卷弹出或提交后仍继续，直到你点击“结束并导出”。')
            elif kind=='event':
                if data['kind']=='clock_exchange':self.clocks.append(data)
                elif data['kind']=='manual_event':self.markers.append((data['pc_seconds'],label(data['event'])))
                else:
                    recent=[p for p in self.clocks if p['session_id']==data['session_id'] and abs(p['pc_t4']-data['pc_receive_seconds'])<=30]
                    if len(recent)>=3:
                        best=min(recent,key=lambda p:p['rtt_seconds'])
                        offset=((best['quest_t2']-best['pc_t1'])+(best['quest_t3']-best['pc_t4']))/2
                        self.markers.append((data['app_seconds']-offset,label(data['event'])))
            elif kind in ('done','export_error'):
                self.start_button.configure(state='normal');self.target_entry.configure(state='normal')
                self.stop_button.configure(state='disabled');self.mark_button.configure(state='disabled')
                if kind=='done':
                    self.status.set(('已结束并导出。' if not data['error'] else '采集中断，已有数据已导出：'+data['error'])+
                                    f" 共 {data['samples']} 个真实样本，{data['unity_events']} 个 Unity 事件。")
                else:self.status.set('导出错误：'+data+'；原始文件仍保留在本次文件夹。')
                if self.closing:self.root.destroy();return
        if self.bridge:
            now=time.perf_counter();recent=[p for p in self.clocks if now-p['pc_t4']<10 and p['session_id']==self.bridge.session]
            sync='Unity 软件校时有效' if len(recent)>=3 else '等待 Unity 连接/校时；原始呼吸持续记录'
            self.details.set(f'已记录 {now-self.start_pc:.1f} 秒　|　{sync}　|　采集窗口独立于 Unity')
        self.draw();self.root.after(100,self.tick)

    def draw(self):
        c=self.canvas;c.delete('all');w,h=c.winfo_width(),c.winfo_height()
        c.create_text(18,14,text='原始胸带受力 N（最近 60 秒）',anchor='nw',fill='#183441')
        if len(self.points)<2:return
        end=self.points[-1][0];begin=max(self.start_pc,end-60)
        points=[p for p in self.points if p[0]>=begin]
        low=min(p[1] for p in points);high=max(p[1] for p in points);pad=max(.05,(high-low)*.1);low-=pad;high+=pad
        span=max(1,end-begin)
        for i in range(6):
            yy=40+(h-100)*i/5;c.create_line(60,yy,w-20,yy,fill='#e3eaef')
            c.create_text(8,yy,text=f'{high-(high-low)*i/5:.1f}',anchor='w')
        current=[];previous=None
        for t,value in points:
            if previous is not None and t-previous>.5:
                if len(current)>=4:c.create_line(*current,fill='#087f8c',width=2)
                current=[]
            current.extend((60+(t-begin)/span*(w-80),40+(high-value)/(high-low)*(h-100)));previous=t
        if len(current)>=4:c.create_line(*current,fill='#087f8c',width=2)
        for t,name in self.markers:
            if begin<=t<=end and not name.startswith(('估计吸气','吸气确认')):
                x=60+(t-begin)/span*(w-80);c.create_line(x,35,x,h-60,fill='#a94388',dash=(4,3))
                c.create_text(x+3,h-48,text=name,anchor='nw',fill='#79356d',angle=15)
        c.create_text(65,h-16,text=f'{begin-self.start_pc:.1f} s',anchor='w')
        c.create_text(w-25,h-16,text=f'{end-self.start_pc:.1f} s',anchor='e')

    def open_folder(self):
        path=self.folder or ROOT;path.mkdir(parents=True,exist_ok=True);os.startfile(str(path))

    def close(self):
        if self.thread and self.thread.is_alive():self.closing=True;self.stop()
        else:self.root.destroy()

if __name__=='__main__':
    root=tk.Tk();RecorderWindow(root);root.mainloop()
