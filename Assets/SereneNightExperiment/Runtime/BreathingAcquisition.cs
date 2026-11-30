using System;
using System.IO;
using UnityEngine;

// Owns the UDP worker independently of the old orb and eye tracking availability.
[DefaultExecutionOrder(-300)]
public sealed class BreathingAcquisition : MonoBehaviour
{
    public static BreathingAcquisition Instance {get;private set;}
    public string SessionPrefix {get;private set;}
    public string Status=>recorder?.Status??"unavailable";
    public string Error=>startError??recorder?.Error;
    public string DetectorStatus=>recorder?.DetectorStatus??"unavailable";
    [SerializeField] string acquisitionStatus,inhaleStatus,recordingPath;
    ExperimentGroupController experiment;
    BreathStreamRecorder recorder;
    string startError;
    bool paused,stopped;
    int previousQuestion=-1;
    ExperimentPhase previousPhase=(ExperimentPhase)(-1);

    public static void Ensure(ExperimentGroupController owner)
    {
        if(Instance) {Instance.experiment=owner;return;}
        var go=new GameObject("Breathing Acquisition");
        go.transform.SetParent(owner.transform,false);
        var acquisition=go.AddComponent<BreathingAcquisition>();
        acquisition.experiment=owner;
    }

    void Awake()
    {
        if(Instance && Instance!=this) {Destroy(gameObject);return;}
        Instance=this;
#if UNITY_EDITOR || UNITY_STANDALONE_WIN
        string folder=Directory.Exists("D:/") ? "D:/Codexput/SereneNightResponses/EyeTracking" : Path.Combine(QuestionnaireView.ResponseDirectory,"EyeTracking");
#else
        string folder=Path.Combine(Application.persistentDataPath,"EyeTracking");
#endif
        SessionPrefix=Path.Combine(folder,DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff")+"_"+Guid.NewGuid().ToString("N"));
        try {
            Directory.CreateDirectory(folder);
            double before=BreathStreamRecorder.MonotonicSeconds,app=Time.realtimeSinceStartupAsDouble;
            double after=BreathStreamRecorder.MonotonicSeconds;
            recorder=new BreathStreamRecorder(SessionPrefix+".csv",app,(before+after)/2);
            recordingPath=recorder.RespirationPath;
            Debug.Log("Respiration CSV: "+recorder.RespirationPath+"; UDP 5006",this);
            if(recorder.Error!=null)Debug.LogError("Respiration unavailable: "+recorder.Error,this);
        } catch(Exception e) {startError=e.Message;Debug.LogError("Respiration unavailable: "+e.Message,this);}
    }

    void Update()
    {
        acquisitionStatus=Error??Status;inhaleStatus=DetectorStatus;
        if(recorder==null || !experiment)return;
        recorder.SetContext(Time.frameCount,(int)experiment.RunningGroup,(int)experiment.Phase,
            experiment.questionnaire?experiment.questionnaire.CurrentQuestionIndex:-1,
            experiment.TransitionedAt,!paused);
        if(previousPhase!=experiment.Phase) {
            if((int)previousPhase>=0)recorder.RecordEvent("phase_"+previousPhase+"_end");
            recorder.RecordEvent("phase_"+experiment.Phase+"_start");
            if(experiment.Phase==ExperimentPhase.Questionnaire && previousPhase==ExperimentPhase.Transitioning)recorder.RecordEvent("questionnaire_animation_end");
            if(experiment.Phase==ExperimentPhase.Completed)recorder.RecordEvent("questionnaire_submitted");
            previousPhase=experiment.Phase;
        }
        int question=experiment.questionnaire && experiment.questionnaire.EyeUIInteractable &&
            experiment.Phase==ExperimentPhase.Questionnaire?experiment.questionnaire.CurrentQuestionIndex:-1;
        if(question!=previousQuestion) {
            if(previousQuestion>=0)recorder.RecordEvent("question_"+previousQuestion+"_end");
            if(question>=0)recorder.RecordEvent("question_"+question+"_start");
            previousQuestion=question;
        }
        while(recorder.TryTakeInhalation(out double onset))if(!paused)experiment.NotifySensorInhalation(onset);
    }

    public void Mark(string name)
    {
        if(recorder==null || !experiment)return;
        recorder.SetContext(Time.frameCount,(int)experiment.RunningGroup,(int)experiment.Phase,
            experiment.questionnaire?experiment.questionnaire.CurrentQuestionIndex:-1,
            experiment.TransitionedAt,!paused);
        recorder.RecordEvent(name);
    }

    void OnApplicationPause(bool value) {paused=value;recorder?.RecordEvent(value?"app_paused":"app_resumed");}
    void OnApplicationQuit()=>Stop();
    void OnDisable()=>Stop();
    void OnDestroy() {Stop();if(Instance==this)Instance=null;}
    void Stop()
    {
        if(stopped)return;stopped=true;recorder?.Dispose();
        if(Error!=null)Debug.LogError("Respiration recording: "+Error,this);
    }
}
