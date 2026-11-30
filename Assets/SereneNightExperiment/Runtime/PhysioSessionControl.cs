using System;
using System.IO;
using UnityEngine;

// Same-computer control. Device data and timestamps still travel over UDP/LSL.
public sealed class PhysioSessionControl : MonoBehaviour
{
    public const string ControlPath="D:/Codexput/PhysioSync/unity_control.json";
    public const string StatusPath="D:/Codexput/PhysioSync/unity_status.json";
    [Serializable] public class Command { public string id,participant,session,group,command; }
    [Serializable] public class Status {
        public string id,state,group,phase,eyeCsv,error;
        public double utc; public bool clockReady;
    }
    public static bool Active => File.Exists(ControlPath) && (DateTime.UtcNow-File.GetLastWriteTimeUtc(ControlPath)).TotalSeconds<10;
    ExperimentGroupController controller;
    QuestEyeRecorder eyes;
    PhysioUnityBridge bridge;
    string id,state="ready",error="";
    float next;
    bool started,ended;
    void Awake()
    {
        controller=GetComponent<ExperimentGroupController>();
        var cmd=JsonUtility.FromJson<Command>(File.ReadAllText(ControlPath));
        id=cmd.id;
        controller.group=(ExperimentGroup)Enum.Parse(typeof(ExperimentGroup),cmd.group);
        if(!PhysioUnityBridge.Instance) {
            var go=new GameObject("PhysioSync Bridge");go.SetActive(false);
            bridge=go.AddComponent<PhysioUnityBridge>();
            bridge.participant=cmd.participant;bridge.session=cmd.session;bridge.condition=cmd.group;
            go.SetActive(true);
        } else bridge=PhysioUnityBridge.Instance;
        eyes=GetComponent<QuestEyeRecorder>();
        if(eyes)eyes.SampleUpdated+=Gaze;
    }
    void Gaze(QuestEyeRecorder.Sample s) {bridge.GazeRay(s.valid,s.origin,s.direction,s.time,s.inputTime,s.newInput,s.status,s.area);}
    void Update()
    {
        if(Time.realtimeSinceStartup<next)return;next=Time.realtimeSinceStartup+.2f;
        try {
            if(Active) {
                var cmd=JsonUtility.FromJson<Command>(File.ReadAllText(ControlPath));
                if(cmd.id==id && cmd.command=="start" && !started) {
                    started=true;state="recording";bridge.Mark("SESSION_START");
                    controller.StartExperiment();
                }
                if(cmd.id==id && cmd.command=="stop" && !ended) {
                    ended=true;state="stopped";bridge.Mark("SESSION_END");
                }
            }
            if(controller.Phase==ExperimentPhase.InvalidSetup) {error="Unity experiment setup invalid";state="error";}
            var status=new Status{id=id,state=state,group=controller.group.ToString(),phase=controller.Phase.ToString(),
                eyeCsv=eyes?eyes.CsvPath:null,error=error,utc=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/1000d,
                clockReady=bridge.LastSyncAge<3 && bridge.LastRttSeconds>=0};
            // Readers tolerate a transient partial file and retry next tick.
            File.WriteAllText(StatusPath,JsonUtility.ToJson(status));
        } catch(IOException) {} catch(Exception e) {error=e.Message;state="error";}
    }
    void OnDestroy() {if(eyes)eyes.SampleUpdated-=Gaze;}
}
