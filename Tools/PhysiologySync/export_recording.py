"""Export one manually bounded recording without editing or filling raw samples."""
import csv
import html
import json
import math
from pathlib import Path

PHASES={'Ready':'准备','Mindfulness':'正念体验','Exposure':'暴露体验','Music':'音乐体验',
        'WaitingForInhale':'等待吸气','Transitioning':'问卷过渡动画','Questionnaire':'问卷填写',
        'Completed':'已提交','Aborted':'实验中止','InvalidSetup':'配置错误'}

def label(name):
    if name.startswith('phase_') and name.endswith(('_start','_end')):
        stem,edge=name[6:].rsplit('_',1)
        return PHASES.get(stem,stem)+('开始' if edge=='start' else '结束')
    names={'manual_record_start':'手动开始记录','manual_record_stop':'手动结束记录',
           'questionnaire_animation_started':'问卷动画开始','questionnaire_animation_end':'问卷动画结束',
           'questionnaire_submitted':'问卷提交','inhale_estimated_onset':'估计吸气起点',
           'inhale_confirmed':'吸气确认','unity_session_end':'Unity 会话结束'}
    return names.get(name,name)

def export_recording(folder,start_pc,stop_pc,error=None):
    folder=Path(folder)
    logs=[]
    for p in folder.glob('*.jsonl'):
        for line in p.read_text(encoding='utf-8').splitlines():
            try:logs.append(json.loads(line))
            except json.JSONDecodeError:pass
    clocks=[r for r in logs if r.get('kind')=='clock_exchange']
    events=[]
    for r in logs:
        if r.get('kind') not in ('unity_event','manual_event'):continue
        if r['kind']=='manual_event':
            pc=r['pc_seconds'];valid=True;offset='';rtt='';basis='pc_monotonic'
        else:
            # Reconstruct using only nearby measurements from the same Unity session.
            c=[c for c in clocks if c['session_id']==r['session_id'] and abs(c['pc_t4']-r['pc_receive_seconds'])<=30]
            valid=len(c)>=3
            best=min(c,key=lambda c:c['rtt_seconds']) if valid else None
            offset=((best['quest_t2']-best['pc_t1'])+(best['quest_t3']-best['pc_t4']))/2 if best else ''
            rtt=best['rtt_seconds'] if best else ''
            pc=r['app_seconds']-offset if best else None
            basis='software_clock_mapping' if best else 'unmapped_unity_clock'
        relative=pc-start_pc if pc is not None else None
        events.append(dict(event=r['event'],label=label(r['event']),relative_seconds=relative,
                           pc_seconds=pc,unity_app_seconds=r.get('app_seconds',''),
                           unity_session=r.get('session_id',''),sync_valid=int(valid),
                           time_basis=basis,clock_offset_seconds=offset,rtt_seconds=rtt,
                           within_recording=int(pc is not None and start_pc<=pc<=stop_pc),
                           pc_receive_seconds=r.get('pc_receive_seconds',pc)))
    events.sort(key=lambda r:float('inf') if r['pc_seconds'] is None else r['pc_seconds'])
    columns=['event','label','relative_seconds','pc_seconds','unity_app_seconds','unity_session',
             'sync_valid','time_basis','clock_offset_seconds','rtt_seconds','within_recording','pc_receive_seconds']
    with (folder/'events.csv').open('x',encoding='utf-8-sig',newline='') as f:
        w=csv.DictWriter(f,columns);w.writeheader();w.writerows(events)
    points=[]
    raw=next(folder.glob('*_vernier_raw.csv'),None)
    with (folder/'raw_data.csv').open('x',encoding='utf-8-sig',newline='') as f:
        w=csv.writer(f)
        w.writerow(['sample_index','elapsed_seconds','pc_receive_seconds','utc_receive','force_N','batch_index','batch_size','nominal_sample_seconds','within_manual_window'])
        if raw:
            with raw.open(encoding='utf-8-sig',newline='') as source:
                for r in csv.DictReader(source):
                    t=float(r['pc_receive_seconds'])-start_pc;v=float(r['force_N'])
                    if not math.isfinite(t) or not math.isfinite(v):continue
                    points.append([t,v])
                    w.writerow([r['sample_index'],repr(t),r['pc_receive_seconds'],r['utc_receive'],r['force_N'],r['batch_index'],r['batch_size'],r['nominal_sample_seconds'],int(start_pc<=float(r['pc_receive_seconds'])<=stop_pc)])
    summary=dict(start_pc_seconds=start_pc,stop_requested_pc_seconds=stop_pc,duration_seconds=stop_pc-start_pc,
                 samples=len(points),unity_sessions=sorted({r['session_id'] for r in logs if r.get('session_id')}),
                 unity_events=sum(r.get('kind')=='unity_event' for r in logs),
                 unmapped_unity_events=sum(r['sync_valid']==0 for r in events),error=error,
                 time_note='Force is original N; timestamps are PC reception time, not validated hardware acquisition time. Unity alignment is software clock estimation.',
                 source_raw_file=raw.name if raw else None)
    (folder/'recording.json').write_text(json.dumps(summary,ensure_ascii=False,indent=2),encoding='utf-8')
    markers=[[r['relative_seconds'],r['label'],r['event']] for r in events if r['within_recording']]
    template='''<!doctype html><html lang="zh-CN"><meta charset="utf-8"><title>呼吸与 Unity 事件</title>
<style>body{font:16px system-ui;margin:28px;color:#183441;background:#f5f8fa}canvas{width:100%;height:460px;background:white;border:1px solid #ccd5dc}table{border-collapse:collapse}th,td{padding:7px 14px;border:1px solid #ccd5dc}input{width:100px}p{line-height:1.6}</style>
<h1>呼吸与 Unity 事件时间轴</h1><p>从手动开始记录起计时；受力为原始 N 值。超过 0.5 秒的接收间隔断开绘制。USB 接收时间与软件校时不等于硬件采样同步精度。</p>
<p>开始 <input id="lo" type="number" value="0" min="0"> 秒　结束 <input id="hi" type="number" min="0"> 秒 <button id="draw">更新范围</button>
<label><input id="breaths" type="checkbox" style="width:auto">显示每次吸气标记</label></p><canvas id="chart"></canvas><p id="hover">移动鼠标查看数值。</p>
<h2>事件明细</h2><p>未校时事件在 CSV 保留 Unity 原始时间，未放到已同步横轴上。</p><table id="table"><tr><th>时间 / 秒</th><th>事件</th></tr></table>
<script>const data=POINTS,markers=MARKERS,duration=DURATION;const c=document.getElementById('chart'),ctx=c.getContext('2d'),lo=document.getElementById('lo'),hi=document.getElementById('hi');hi.value=Math.ceil(duration);let visible=[],a=0,b=1,min,max;
function draw(){a=Number(lo.value);b=Number(hi.value);if(!(b>a))return;c.width=c.clientWidth*devicePixelRatio;c.height=460*devicePixelRatio;ctx.setTransform(devicePixelRatio,0,0,devicePixelRatio,0,0);let w=c.clientWidth;ctx.clearRect(0,0,w,460);visible=data.filter(p=>p[0]>=a&&p[0]<=b);if(!visible.length){ctx.fillText('该范围无样本',70,80);return;}min=Infinity;max=-Infinity;for(const p of visible){min=Math.min(min,p[1]);max=Math.max(max,p[1]);}let pad=Math.max(.02,(max-min)*.1);min-=pad;max+=pad;ctx.font='13px system-ui';ctx.fillStyle='#183441';ctx.strokeStyle='#dde5ea';for(let i=0;i<=5;i++){let y=35+65*i,x=65+(w-95)*i/5;ctx.beginPath();ctx.moveTo(65,y);ctx.lineTo(w-30,y);ctx.stroke();ctx.fillText((max-(max-min)*i/5).toFixed(2),8,y+4);ctx.fillText((a+(b-a)*i/5).toFixed(1),x-8,420);}ctx.fillText('受力 N',8,18);ctx.fillText('手动开始后的时间 / 秒',w/2-60,450);ctx.strokeStyle='#087f8c';ctx.lineWidth=1.5;ctx.beginPath();let prev=null;for(const p of visible){let x=65+(p[0]-a)/(b-a)*(w-95),y=35+(max-p[1])/(max-min)*325;if(!prev||p[0]-prev[0]>.5)ctx.moveTo(x,y);else ctx.lineTo(x,y);prev=p;}ctx.stroke();let n=0;for(const m of markers){if(m[0]<a||m[0]>b)continue;let breath=m[2].startsWith('inhale');if(breath&&!document.getElementById('breaths').checked)continue;let x=65+(m[0]-a)/(b-a)*(w-95);ctx.strokeStyle=breath?'#dc9b43':'#a94388';ctx.beginPath();ctx.moveTo(x,35);ctx.lineTo(x,360);ctx.stroke();ctx.save();ctx.translate(x+3,370+((n++)%2)*16);ctx.rotate(-Math.PI/12);ctx.fillText(m[1],0,0);ctx.restore();}}
c.onmousemove=e=>{if(!visible.length)return;let target=a+(e.offsetX-65)/(c.clientWidth-95)*(b-a),l=0,r=visible.length-1;while(l<r){let m=(l+r)>>1;if(visible[m][0]<target)l=m+1;else r=m;}let p=visible[l];document.getElementById('hover').textContent=p[0].toFixed(3)+' s，'+p[1].toFixed(4)+' N';};
const table=document.getElementById('table');for(const m of markers){let tr=document.createElement('tr');for(const s of [m[0].toFixed(3),m[1]]){let td=document.createElement('td');td.textContent=s;tr.append(td);}table.append(tr);}document.getElementById('draw').onclick=draw;document.getElementById('breaths').onchange=draw;window.onresize=draw;draw();</script></html>'''
    template=template.replace('POINTS',json.dumps(points,allow_nan=False)).replace('MARKERS',json.dumps(markers,ensure_ascii=True,allow_nan=False).replace('<','\\u003c')).replace('DURATION',repr(stop_pc-start_pc))
    (folder/'timeline.html').write_text(template,encoding='utf-8')
    return summary
