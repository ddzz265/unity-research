"""Make a standalone HTML time/force chart from a raw Vernier or Unity respiration CSV."""
import argparse
import csv
import html
import json
import math
import time
from pathlib import Path


def render(source, output=None):
    source = Path(source)
    points = []
    events = []
    anchor = None
    with source.open(encoding='utf-8-sig', newline='') as stream:
        for row in csv.DictReader(line for line in stream if not line.startswith('#')):
            if 'force_N' in row:
                t, value = float(row['pc_receive_seconds']), float(row['force_N'])
            elif row.get('kind') == 'sample':
                if row.get('unit') != 'N':
                    continue
                t = float(row['receive_app_seconds'])
                value = float(row['value'])
            else:
                if row.get('kind') == 'event':
                    events.append((float(row.get('event_onset_app_seconds') or row['receive_app_seconds']), row['status']))
                continue
            if not math.isfinite(t) or not math.isfinite(value):
                continue
            if anchor is None:
                anchor = t
            points.append([t - anchor, value])
    if not points:
        raise ValueError('No real Force samples in this CSV; check acquisition and device connection.')
    points.sort()
    events = [[t - anchor, name] for t, name in events]
    if output:
        output = Path(output)
    else:
        folder = Path('D:/Codexput/SereneNightResponses/Plots')
        folder.mkdir(parents=True, exist_ok=True)
        output = folder / (source.stem + '_' + time.strftime('%Y%m%d_%H%M%S') + '.html')
    page = '''<!doctype html><html lang="zh-CN"><meta charset="utf-8">
<title>呼吸随时间变化</title><style>body{font:16px system-ui;margin:28px;color:#203342;background:#f5f8fa}canvas{width:100%;height:440px;background:white;border:1px solid #ccd5dc}input{width:100px}p{line-height:1.6}table{border-collapse:collapse}td,th{padding:6px 18px;border:1px solid #ccd5dc}</style>
<h1>呼吸随时间变化</h1><p>FILE_NAME</p>
<p>横轴：从首个样本起的接收时间（秒）；纵轴：胸带受力（N）。这是呼吸努力的代理信号，不是肺容量。超过 0.5 秒的接收间隔断开绘制。USB 批量返回的样本可共享接收时刻，未伪造硬件时间戳。</p>
<label>起点 <input id="start" type="number" min="0" value="0" step="1"></label>
<label>终点 <input id="end" type="number" min="0" step="1"></label><button id="show">更新范围</button>
<canvas id="plot"></canvas><p id="readout">在曲线上移动鼠标可查看最近样本。</p><div id="events"></div>
<script>const data=POINT_DATA,events=EVENT_DATA;
const c=document.getElementById('plot'),ctx=c.getContext('2d'),a=document.getElementById('start'),b=document.getElementById('end');
b.value=Math.ceil(data[data.length-1][0]);let visible=[],min,max,lo,hi;
function draw(){lo=Number(a.value);hi=Number(b.value);if(!(hi>lo))return;
c.width=Math.max(700,c.clientWidth)*devicePixelRatio;c.height=440*devicePixelRatio;ctx.setTransform(devicePixelRatio,0,0,devicePixelRatio,0,0);
const w=c.width/devicePixelRatio,h=440;ctx.clearRect(0,0,w,h);visible=data.filter(p=>p[0]>=lo&&p[0]<=hi);if(!visible.length)return;
min=Infinity;max=-Infinity;for(const p of visible){min=Math.min(min,p[1]);max=Math.max(max,p[1]);}let pad=Math.max(.02,(max-min)*.08);min-=pad;max+=pad;
ctx.font='13px system-ui';ctx.fillStyle='#203342';ctx.strokeStyle='#dae3e9';
for(let i=0;i<=5;i++){let y=25+i*72;ctx.beginPath();ctx.moveTo(65,y);ctx.lineTo(w-20,y);ctx.stroke();ctx.fillText((max-i*(max-min)/5).toFixed(2),8,y+4);let x=65+i*(w-85)/5;ctx.fillText((lo+i*(hi-lo)/5).toFixed(1),x-10,410);}
ctx.fillText('N',12,16);ctx.fillText('时间 (s)',w/2,435);ctx.strokeStyle='#087f8c';ctx.lineWidth=1.5;ctx.beginPath();let previous=null;
for(const p of visible){let x=65+(p[0]-lo)/(hi-lo)*(w-85),y=25+(max-p[1])/(max-min)*360;if(!previous||p[0]-previous[0]>.5)ctx.moveTo(x,y);else ctx.lineTo(x,y);previous=p;}ctx.stroke();
ctx.strokeStyle='#d88728';for(const e of events){if(e[0]<lo||e[0]>hi||e[1]!=='inhale_confirmed')continue;let x=65+(e[0]-lo)/(hi-lo)*(w-85);ctx.beginPath();ctx.moveTo(x,25);ctx.lineTo(x,385);ctx.stroke();}}
c.onmousemove=e=>{if(!visible.length)return;const t=lo+(e.offsetX-65)/(c.clientWidth-85)*(hi-lo);let left=0,right=visible.length-1;while(left<right){let m=(left+right)>>1;if(visible[m][0]<t)left=m+1;else right=m;}let p=visible[left];document.getElementById('readout').textContent=`时间 ${p[0].toFixed(3)} s，受力 ${p[1].toFixed(4)} N`;};
document.getElementById('show').onclick=draw;window.onresize=draw;
const box=document.getElementById('events');let previous=null;const title=document.createElement('h2');title.textContent='检测与实验事件';box.append(title);const table=document.createElement('table');for(const e of events){const tr=document.createElement('tr');let rate='';if(e[1]==='inhale_confirmed'){if(previous!==null&&e[0]>previous)rate=(60/(e[0]-previous)).toFixed(1)+' 次/分（检测估计）';previous=e[0];}for(const s of [e[0].toFixed(3)+' s',e[1],rate]){const td=document.createElement('td');td.textContent=s;tr.append(td);}table.append(tr);}box.append(table);draw();</script></html>'''
    page = page.replace('FILE_NAME', html.escape(source.name)).replace('POINT_DATA', json.dumps(points, allow_nan=False)).replace('EVENT_DATA', json.dumps(events, allow_nan=False))
    with output.open('x', encoding='utf-8') as stream:
        stream.write(page)
    return output


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('csv_path')
    parser.add_argument('--output')
    parser.add_argument('--open', action='store_true', help='Open the generated local chart')
    args = parser.parse_args()
    result = render(args.csv_path, args.output)
    print(result)
    if args.open:
        import os
        os.startfile(str(result))
