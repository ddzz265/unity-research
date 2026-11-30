using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// A common neutral lobby; therapy scenes retain their own experiment and questionnaire flow.
public sealed class PretestTherapyEntrance : MonoBehaviour
{
    public Button[] buttons;
    public Text status;
    bool loading;

    public void Mindfulness() => Enter("Serene_Night_MindfulnessPretest");
    public void Exposure() => Enter("Serene_Night_ExposurePretest");
    public void Music() => Enter("Serene_Night_MusicPretest");

    void Enter(string scene)
    {
        if(loading)return;
        if(!Application.CanStreamedLevelBeLoaded(scene)) {
            status.text="场景未加入构建列表，请联系研究者。";
            Debug.LogError("Therapy scene unavailable: "+scene,this);
            return;
        }
        loading=true;
        foreach(var button in buttons)if(button)button.interactable=false;
        status.text="正在进入体验，请保持舒适姿势…";
        SceneManager.LoadSceneAsync(scene,LoadSceneMode.Single);
    }
}

