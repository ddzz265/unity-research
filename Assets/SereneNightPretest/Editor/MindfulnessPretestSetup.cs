using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class MindfulnessPretestSetup
{
    public const string PathToScene="Assets/Scenes/Serene_Night_MindfulnessPretest.unity";
    const string Root="Assets/SereneNightPretest/Questionnaires";
    [Serializable] public class Definition {public string name,instruction;public int min,max;public string[] labels,questions;}
    [Serializable] public class Definitions {public Definition[] suites;}
    public static void Apply()
    {
        var definitions=JsonUtility.FromJson<Definitions>(File.ReadAllText("D:/Codexput/2026-11-17/probuilder-xr-2/work/pretest-20261129/suites.json"));
        Directory.CreateDirectory(Root);AssetDatabase.Refresh();
        var data=definitions.suites.Select(d=>{
            var item=ScriptableObject.CreateInstance<QuestionnaireContent>();
            item.questionnaireQuestions=d.questions.Select((q,i)=>new QuestionnaireQuestion {
                question=q,instructionBefore=i==0?d.instruction:"",choicesType=ChoicesType.Single,
                choiceLabels=d.labels.ToList(),minScore=d.min,maxScore=d.max,wholeNumber=true,canSkipQuestion=false
            }).ToList();
            AssetDatabase.CreateAsset(item,Root+"/"+d.name+".asset");return item;
        }).ToArray();
        if(File.Exists(PathToScene))throw new Exception("Pretest scene exists; refusing overwrite.");
        if(!AssetDatabase.CopyAsset(PretestLabBuilder.ScenePath,PathToScene))throw new Exception("Could not copy laboratory.");
        var scene=EditorSceneManager.OpenScene(PathToScene);
        var view=UnityEngine.Object.FindAnyObjectByType<QuestionnaireView>(FindObjectsInactive.Include);
        view.name="Mindfulness Pretest Questionnaire";view.questionnaires=data;view.selectedQuestionnaire=0;
        view.showOnStart=false;view.gameObject.SetActive(true);
        GameObject.Find("Lab Information").SetActive(false);
        var flow=new GameObject("Mindfulness Pretest Flow").AddComponent<MindfulnessPretestFlow>();flow.view=view;
        EditorSceneManager.SaveScene(scene);
        var list=EditorBuildSettings.scenes.ToList();list.Add(new EditorBuildSettingsScene(PathToScene,true));EditorBuildSettings.scenes=list.ToArray();
        AssetDatabase.SaveAssets();
        File.WriteAllText("D:/Codexput/2026-11-17/probuilder-xr-2/outputs/Pretest_20261129/setup.txt","Created dedicated mindfulness pretest lab: 21+20+9 questions, 3 introductory pages; explicit Start Mindfulness button.\n");
        Debug.Log("MINDFULNESS_PRETEST_SETUP_OK");
    }
    public static void Open() {EditorSceneManager.OpenScene(PathToScene);EditorApplication.ExecuteMenuItem("Window/General/Game");}
}
