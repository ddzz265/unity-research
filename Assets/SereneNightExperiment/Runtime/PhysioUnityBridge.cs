using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Text;
using UnityEngine;

// Attach once to a root object. Each launch creates a new source ID and local backup.
public sealed class PhysioUnityBridge : MonoBehaviour
{
    public static PhysioUnityBridge Instance { get; private set; }
    public string collectorIP = "127.0.0.1";
    public int collectorPort = 5010;
    public string participant = "TEST";
    public string session = "S01";
    public string condition = "UNSET";
    public bool showStatus = false;
    public double LastRttSeconds { get; private set; } = -1;
    public double LastSyncAge => Now - lastPong;
    public int UnacknowledgedEvents => pending.Count;
    public string BackupPath { get; private set; }
    private static double Now => System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;

    [Serializable] public class Packet
    {
        public string kind, source, label, participant, session, condition, coordinateSpace;
        public long seq;
        public double t, t0, s1, s2, t3, deviceTime;
        public bool valid, newInput;
        public double unityAppTime,inputUpdateTime;
        public string status,area;
        public float dx,dy,dz;
        public float ox, oy, oz, qx, qy, qz, qw;
    }
    private sealed class Pending { public string json; public double sent; public bool warned; }
    private readonly Dictionary<long, Pending> pending = new Dictionary<long, Pending>();
    private UdpClient udp;
    private StreamWriter backup;
    private string source;
    private long seq;
    private double nextPing, lastPong = -1e12;
    private bool owner;
    private double nextNetworkWarning;

    private void Awake()
    {
        if (Instance != null) { Destroy(gameObject); return; }
        Instance = this; owner = true;
        DontDestroyOnLoad(gameObject);
        source = Guid.NewGuid().ToString("N");
        BackupPath = Path.Combine(@"D:\Codexput\SereneNightResponses\UnityBridge", "physio_unity_" + source + ".jsonl");
        Directory.CreateDirectory(Path.GetDirectoryName(BackupPath));
        backup = new StreamWriter(BackupPath, false, new UTF8Encoding(false)) { AutoFlush = true };
        udp = new UdpClient();
        udp.Connect(collectorIP, collectorPort);
        Debug.Log("Physio local backup: " + BackupPath);
        Mark("CLIENT_START");
    }
    private Packet NewPacket(string kind)
    {
        return new Packet { kind=kind, source=source, seq=++seq, t=Now,
            participant=participant, session=session, condition=condition };
    }
    private void SendRaw(string json)
    {
        try { var bytes=Encoding.UTF8.GetBytes(json); udp.Send(bytes, bytes.Length); }
        catch (SocketException ex)
        {
            if (Now > nextNetworkWarning) { Debug.LogWarning("Physio network: " + ex.Message); nextNetworkWarning=Now+5; }
        }
    }
    private void Send(Packet packet, bool reliable=false)
    {
        string json=JsonUtility.ToJson(packet);
        // Logged before sending. Gaze packets are not retransmitted; sequence IDs expose gaps.
        backup.WriteLine(json);
        if (reliable) pending.Add(packet.seq, new Pending { json=json, sent=Now });
        SendRaw(json);
    }
    public void Mark(string label)
    {
        if (!owner || backup == null) return;
        var packet=NewPacket("event"); packet.label=label; Send(packet, true);
    }
    // Preserve API pose without guessing handedness or converting into world coordinates.
    public void GazePose(bool valid, Vector3 position, Quaternion orientation, double deviceTime, string coordinateSpace)
    {
        var p=NewPacket("gaze"); p.valid=valid; p.deviceTime=deviceTime; p.coordinateSpace=coordinateSpace;
        p.ox=position.x; p.oy=position.y; p.oz=position.z;
        p.qx=orientation.x; p.qy=orientation.y; p.qz=orientation.z; p.qw=orientation.w;
        Send(p);
    }
    public void GazeRay(bool valid, Vector3 origin, Vector3 direction, double appTime, double inputTime, bool newInput, string status, string area) {
        var p=NewPacket("gaze");p.valid=valid;p.ox=origin.x;p.oy=origin.y;p.oz=origin.z;
        p.dx=direction.x;p.dy=direction.y;p.dz=direction.z;p.unityAppTime=appTime;p.inputUpdateTime=inputTime;
        p.newInput=newInput;p.status=status;p.area=area;p.coordinateSpace="Unity_world";Send(p);
    }
    private void Update()
    {
        double now=Now;
        if (now >= nextPing)
        {
            var ping=NewPacket("ping"); ping.t0=ping.t; Send(ping); nextPing=now+1;
        }
        try
        {
            while (udp.Available > 0)
            {
                System.Net.IPEndPoint peer=null;
                byte[] bytes=udp.Receive(ref peer);
                double received=Now;
                var p=JsonUtility.FromJson<Packet>(Encoding.UTF8.GetString(bytes));
                if (p.kind == "ack") pending.Remove(p.seq);
                if (p.kind == "pong" && p.source == source)
                {
                    LastRttSeconds=(received-p.t0)-(p.s2-p.s1); lastPong=received;
                    var sync=NewPacket("sync"); sync.t0=p.t0; sync.s1=p.s1; sync.s2=p.s2; sync.t3=received;
                    Send(sync);
                }
            }
        }
        catch (Exception ex) when (ex is SocketException || ex is ArgumentException)
        {
            if (Now > nextNetworkWarning) { Debug.LogWarning("Physio receive: " + ex.Message); nextNetworkWarning=Now+5; }
        }
        foreach (var entry in pending)
        {
            var item=entry.Value;
            if (now-item.sent > 1) { SendRaw(item.json); item.sent=now; }
            if (!item.warned && pending.Count > 100)
            { Debug.LogError("Physio events are not being acknowledged. Check collector/network."); item.warned=true; }
        }
    }
    private void OnGUI()
    {
        if (showStatus) GUI.Label(new Rect(12,12,700,60),
            $"Physio sync age {LastSyncAge:F1}s | RTT {LastRttSeconds*1000:F1}ms | pending events {pending.Count}");
    }
    private void OnDestroy()
    {
        if (!owner) return;
        if (pending.Count > 0) Debug.LogWarning("Physio closed with unacknowledged events; recover from " + BackupPath);
        backup?.Dispose(); udp?.Close(); Instance=null;
    }
}
