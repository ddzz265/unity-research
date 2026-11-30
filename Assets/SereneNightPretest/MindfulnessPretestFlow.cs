using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class MindfulnessPretestFlow : MonoBehaviour
{
    public QuestionnaireView view;
    [SerializeField] string therapyScene = "Serene_Night_Experiment";
    [SerializeField] string therapyName = "正念";
    [SerializeField] string completionMessage = "三套前测问卷已完成。";
    bool loading;

    IEnumerator Start()
    {
        view.showOnStart=false;view.useSettlingFeedback=false;
        view.Submitted+=NextSuite;
#if (UNITY_ANDROID || UNITY_VISIONOS) && !UNITY_EDITOR
        while(true) {
            var head=UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.Head);
            if(head.isValid && (!head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked,out bool tracked) || tracked))break;
            yield return null;
        }
#endif
        yield return null;
        var background=gameObject.AddComponent<QuestionnaireBackgroundBlur>();
        if(!background.Initialize(Camera.main))yield break;
        background.SetBlur(false);background.SetUIVisible(true);
        view.selectedQuestionnaire=0;view.Prepare();view.SetRenderCamera(background.UICamera);view.Show();
    }
    void NextSuite()
    {
        if(view.selectedQuestionnaire+1<view.questionnaires.Length) {
            view.selectedQuestionnaire++;
            // Reuse the visible canvas at its original world pose, including on section changes.
            view.Begin();view.SetExpansion(1);view.SetPresentation(1);
        } else view.ShowCompletion(completionMessage, "开始" + therapyName, BeginTherapy);
    }
    public void BeginMindfulness() => BeginTherapy();

    void BeginTherapy()
    {
        if(loading)return;
        if(!Application.CanStreamedLevelBeLoaded(therapyScene)) {
            view.ShowCompletion(therapyName + "场景未加入构建列表，请联系研究者。", "开始" + therapyName, BeginTherapy);
            return;
        }
        loading=true;SceneManager.LoadSceneAsync(therapyScene);
    }
    void OnDestroy() {if(view)view.Submitted-=NextSuite;}
}
