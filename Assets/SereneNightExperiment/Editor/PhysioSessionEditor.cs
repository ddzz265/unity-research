#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
[InitializeOnLoad]
public static class PhysioSessionEditor
{
    static double next;
    static PhysioSessionEditor() {EditorApplication.update+=Poll;}
    static void Poll()
    {
        if(EditorApplication.timeSinceStartup<next || EditorApplication.isCompiling || EditorApplication.isUpdating)return;
        next=EditorApplication.timeSinceStartup+.5;
        try {
            if(!PhysioSessionControl.Active)return;
            var c=JsonUtility.FromJson<PhysioSessionControl.Command>(File.ReadAllText(PhysioSessionControl.ControlPath));
            if(c.command=="prepare" && EditorApplication.isPlaying && File.Exists(PhysioSessionControl.StatusPath)) {
                var previous=JsonUtility.FromJson<PhysioSessionControl.Status>(File.ReadAllText(PhysioSessionControl.StatusPath));
                if(previous.id!=c.id) {EditorApplication.isPlaying=false;return;}
            }
            if(c.command=="prepare" && !EditorApplication.isPlayingOrWillChangePlaymode)EditorApplication.isPlaying=true;
            // Give the runtime time to send SESSION_END before stopping Play.
            if(c.command=="stop" && EditorApplication.isPlaying && File.Exists(PhysioSessionControl.StatusPath)) {
                var s=JsonUtility.FromJson<PhysioSessionControl.Status>(File.ReadAllText(PhysioSessionControl.StatusPath));
                if(s.id==c.id && s.state=="stopped")EditorApplication.isPlaying=false;
            }
        } catch(IOException) {} catch(System.ArgumentException) {}
    }
}
#endif
