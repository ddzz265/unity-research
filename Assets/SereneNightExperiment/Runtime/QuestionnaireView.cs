using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.XR.Interaction.Toolkit.UI;

public class QuestionnaireView : MonoBehaviour
{
    public QuestionnaireContent[] questionnaires;
    public int selectedQuestionnaire;
    public Font font;
    public bool showOnStart = true;
    [NonSerialized] public bool useSettlingFeedback;
    public bool IsPrepared => panel != null;
    public bool IsVisible => panel && panel.gameObject.activeInHierarchy;
    // Read-only research observation; does not dispatch UI events.
    public int CurrentQuestionIndex => index;
    public bool EyeUIInteractable => presentation && presentation.interactable && IsVisible;
    public bool TryGetEyePanelUV(Ray ray,out Vector2 uv)
    {
        uv=new Vector2(float.NaN,float.NaN);
        if(!IsVisible || PresentationAlpha<=.01f)return false;
        var plane=new Plane(panel.forward,panel.position);
        if(!plane.Raycast(ray,out float distance) || distance<0)return false;
        Vector2 point=panel.InverseTransformPoint(ray.GetPoint(distance));
        Rect rect=panel.rect;
        if(!rect.Contains(point))return false;
        float radius=surface?Mathf.Clamp(surface.radius,0,Mathf.Min(rect.width,rect.height)*.5f):0;
        Vector2 edge=new Vector2(Mathf.Max(0,Mathf.Abs(point.x-rect.center.x)-(rect.width*.5f-radius)),
            Mathf.Max(0,Mathf.Abs(point.y-rect.center.y)-(rect.height*.5f-radius)));
        if(edge.sqrMagnitude>radius*radius)return false;
        uv=new Vector2((point.x-rect.xMin)/rect.width,(point.y-rect.yMin)/rect.height);
        return true;
    }
    public event Action Submitted;
    int index;
    bool submitted, showingEvaluationNotice, showingSectionNotice;
    string completionMessage="已提交，感谢你的回答。", completionButton;
    Action completionAction;
    readonly List<HashSet<int>> choices = new();
    float[] scores;
    bool[] answered, skipped;
    RectTransform panel, content;
    CanvasGroup presentation;
    RoundedPanel surface;
    Image panelSkin;
    static readonly Color Cyan = new Color(.12f,.9f,.94f,1f);
    const string GridPath = "FloatGrids/Design System/UI Components/";
    Mask unfoldingMask;
    public Vector2 PanelSize => panel ? panel.sizeDelta : Vector2.zero;
    public float PresentationAlpha => presentation ? presentation.alpha : 0f;
    Text status, nextButtonLabel;
    Button previousButton, nextButton;
    readonly List<Action<bool>> radioStates = new();
    const float ChoiceSink=9f;
    Coroutine choiceSettling;
    readonly List<RectTransform> optionRects = new();
    QuestionnaireContent Content => questionnaires[selectedQuestionnaire];
    public static string ResponseDirectory {
        get {
#if UNITY_EDITOR
            return Path.GetFullPath(Path.Combine(Application.dataPath, "../Responses"));
#else
            return Path.Combine(Application.persistentDataPath, "Responses");
#endif
        }
    }
    IEnumerator Start()
    {
        if(!showOnStart)yield break;
        Prepare();
        if(!panel)yield break;
#if (UNITY_VISIONOS || UNITY_ANDROID) && !UNITY_EDITOR
        // Wait for a tracked camera before placing the panel in the world.
        while(true) {
            var head=UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.Head);
            if(head.isValid && (!head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked,out bool tracked) || tracked))break;
            yield return null;
        }
#endif
        yield return null;
        Show();
    }
    public void Prepare() { Begin(); SetExpansion(1f); SetPresentation(1f); Canvas.ForceUpdateCanvases(); Hide(); }
    public void Hide() { Application.onBeforeRender-=CenterBeforeFirstRender;if(panel)panel.gameObject.SetActive(false); }
    public void SetRenderCamera(Camera camera) {if(panel)panel.GetComponent<Canvas>().worldCamera=camera;}
    public void ShowCompletion(string message,string buttonText,Action action)
    {
        completionMessage=message;completionButton=buttonText;completionAction=action;
        submitted=true;Draw();
    }
    // Synchronous display for experimental T0: no extra frame, fade or recenter loop.
    public bool Show(float alpha = 1f, bool unfold = false)
    {
        if(!panel)Begin();
        var camera=Camera.main;
        if(!panel || !camera) {Debug.LogError("A main camera and valid questionnaire are required.");return false;}
        panel.SetParent(null,true);
        PlaceAtViewCenter(camera);
        SetPresentation(alpha);
        SetExpansion(unfold?0f:1f);
        panel.gameObject.SetActive(true);
        // Sample the latest tracked pose once before this first visible frame, then remain world-locked.
        Application.onBeforeRender-=CenterBeforeFirstRender;
        Application.onBeforeRender+=CenterBeforeFirstRender;
        return true;
    }
    void PlaceAtViewCenter(Camera camera)
    {
        var head=camera.transform;
        Vector3 forward=head.forward;
        Vector3 up=Vector3.ProjectOnPlane(Vector3.up,forward);
        if(up.sqrMagnitude<.000001f)up=head.up; // The horizon is undefined when looking exactly vertically.
        panel.pivot=new Vector2(.5f,.5f);
        panel.SetPositionAndRotation(head.position+forward*2f,Quaternion.LookRotation(forward,up));
    }
    [BeforeRenderOrder(100)]
    void CenterBeforeFirstRender()
    {
        Application.onBeforeRender-=CenterBeforeFirstRender;
        var camera=Camera.main;
        if(IsVisible && camera)PlaceAtViewCenter(camera);
    }
    public void SetPresentation(float alpha)
    {
        if(!presentation)return;
        presentation.alpha=Mathf.Clamp01(alpha);
        presentation.interactable=presentation.blocksRaycasts=presentation.alpha>=1f;
    }
    public void SetExpansion(float progress)
    {
        if(!panel)return;
        progress=Mathf.Clamp01(progress);
        // Match D_group_BMAH_inhale_demo.html: 1s circular growth + 2s morph,
        // with continuous velocity at the join. Keep the existing final template.
        const float referenceScale=620f/480f;
        float start=100f*referenceScale, grown=220f*referenceScale;
        float elapsed=progress*3f;
        float velocity=Mathf.Min(grown-start,(620f-grown)/2f);
        panel.sizeDelta=new Vector2(JoinedGrowth(elapsed,start,grown,1100f,velocity),
            JoinedGrowth(elapsed,start,grown,620f,velocity));
        surface.radius=Mathf.Lerp(Mathf.Min(panel.sizeDelta.x,panel.sizeDelta.y)/2f,28f,
            SmootherStep((elapsed-1f)/2f));
        var color=panelSkin.color;
        color.a=JoinedGrowth(elapsed,.30f,.42f,.94f,.12f);
        panelSkin.color=color;
        surface.color=progress<1f?Color.white:Color.clear;
        surface.borderColor=surface.color;
        surface.SetVerticesDirty();
        // Content stays at its final size and position; only the surrounding paper grows.
        foreach(RectTransform child in content) {
            var reveal=child.GetComponent<CanvasGroup>();
            if(!reveal)continue;
            float top=-child.anchoredPosition.y;
            float edge=Mathf.Max(Mathf.Abs(top-310f),Mathf.Abs(top+child.sizeDelta.y-310f));
            reveal.alpha=progress>=1f?1f:
                Mathf.Clamp01((panel.sizeDelta.y/2f-edge-2f*referenceScale)/(18f*referenceScale))*
                Mathf.Clamp01((panel.sizeDelta.x-1004f-8f*referenceScale)/(32f*referenceScale));
        }
        unfoldingMask.enabled=progress<1f;
        presentation.interactable=presentation.blocksRaycasts=progress>=1f && presentation.alpha>=1f;
    }
    static float SmootherStep(float t)
    {
        t=Mathf.Clamp01(t);
        return t*t*t*(t*(t*6f-15f)+10f);
    }
    static float JoinedGrowth(float elapsed,float first,float middle,float last,float velocity)
    {
        bool growing=elapsed<=1f;
        float duration=growing?1f:2f;
        float t=Mathf.Clamp01((elapsed-(growing?0f:1f))/duration);
        float t2=t*t,t3=t2*t,t4=t3*t,t5=t4*t;
        float tangent=growing?-4f*t3+7f*t4-3f*t5:t-6f*t3+8f*t4-3f*t5;
        return Mathf.Lerp(growing?first:middle,growing?middle:last,SmootherStep(t))+velocity*duration*tangent;
    }
    void OnDestroy() { Application.onBeforeRender-=CenterBeforeFirstRender;if(panel)Destroy(panel.gameObject); }
    public void Begin()
    {
        if (questionnaires == null || questionnaires.Length == 0 || Content == null || Content.questionnaireQuestions.Count == 0) {
            Debug.LogError("Assign a nonempty QuestionnaireContent in the Inspector."); return;
        }
        choices.Clear();
        foreach (var q in Content.questionnaireQuestions) choices.Add(new HashSet<int>());
        scores = Content.questionnaireQuestions.Select(q => q.minScore).ToArray();
        answered = new bool[scores.Length]; skipped = new bool[scores.Length];
        index = 0; submitted = false; showingEvaluationNotice = false;
        completionMessage="已提交，感谢你的回答。";completionButton=null;completionAction=null;
        showingSectionNotice = !string.IsNullOrEmpty(Content.questionnaireQuestions[0].instructionBefore);
        if (!panel) {
            // Mouse pointers and XR tracked pointers require separate raycasters.
            var go = new GameObject("Questionnaire Canvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster), typeof(TrackedDeviceGraphicRaycaster));
            go.layer=LayerMask.NameToLayer("UI");
            presentation=go.AddComponent<CanvasGroup>();
            go.transform.SetParent(transform, false);
            var canvas = go.GetComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = Camera.main;
            // Rasterise the legacy Chinese font at twice the canvas density, retaining layout and hit boxes.
            go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit=2f;
            panel = go.GetComponent<RectTransform>(); panel.sizeDelta = new Vector2(1100, 620);
            panel.localScale = Vector3.one * .0016f;
            surface=go.AddComponent<RoundedPanel>();surface.radius=28;
            surface.color = Color.clear; surface.borderColor=Color.clear;
            var skin=Grid("Panel/Panel Empty",panel,0,0,1100,620);
            skin.anchorMin=Vector2.zero;skin.anchorMax=Vector2.one;skin.offsetMin=skin.offsetMax=Vector2.zero;
            panelSkin=skin.GetComponent<Image>();panelSkin.color=new Color(.075f,.115f,.15f,.94f);
            panelSkin.raycastTarget=false;
            var edge=Box("Cyan rim",skin,0,0,1100,620).gameObject.AddComponent<RoundedPanel>();
            edge.rectTransform.anchorMin=Vector2.zero;edge.rectTransform.anchorMax=Vector2.one;
            edge.rectTransform.offsetMin=edge.rectTransform.offsetMax=Vector2.zero;
            edge.radius=28;edge.color=Color.clear;edge.borderWidth=2;edge.borderColor=new Color(.12f,.9f,.94f,.65f);edge.raycastTarget=false;
            unfoldingMask=go.AddComponent<Mask>();unfoldingMask.showMaskGraphic=false;unfoldingMask.enabled=false;
            content=new GameObject("Questionnaire Content",typeof(RectTransform)).GetComponent<RectTransform>();
            content.SetParent(panel,false);content.gameObject.layer=go.layer;
            content.anchorMin=content.anchorMax=content.pivot=new Vector2(.5f,.5f);
            content.sizeDelta=new Vector2(1100,620);
        }
        Draw();
    }
    RectTransform Box(string name, Transform parent, float x, float y, float w, float h)
    {
        var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(parent, false); rt.anchorMin = rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0,1);
        rt.gameObject.layer=parent.gameObject.layer;
        if(parent==content)rt.gameObject.AddComponent<CanvasGroup>();
        rt.anchoredPosition = new Vector2(x,-y); rt.sizeDelta = new Vector2(w,h); return rt;
    }
    Text Label(string text, float x,float y,float w,float h,int size = 26, Transform parent = null)
    {
        var t = Box("Label", parent ? parent : content, x,y,w,h).gameObject.AddComponent<Text>();
        t.font = font ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); t.text = text;
        t.fontSize = size; t.color = new Color(.94f,.97f,.99f); t.alignment = TextAnchor.MiddleLeft; t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap; return t;
    }
    RectTransform Grid(string path,Transform parent,float x,float y,float w,float h)
    {
        var prefab=Resources.Load<GameObject>(GridPath+path);
        if(!prefab)throw new InvalidOperationException("Missing FloatGrids prefab: "+path);
        var rt=(RectTransform)Instantiate(prefab,parent,false).transform;
        foreach(var t in rt.GetComponentsInChildren<Transform>(true))t.gameObject.layer=parent.gameObject.layer;
        foreach(var layout in rt.GetComponentsInChildren<LayoutGroup>(true))layout.enabled=false;
        foreach(var fit in rt.GetComponentsInChildren<ContentSizeFitter>(true))fit.enabled=false;
        foreach(var graphic in rt.GetComponentsInChildren<Graphic>(true))graphic.raycastTarget=false;
        rt.anchorMin=rt.anchorMax=rt.pivot=new Vector2(0,1);
        rt.anchoredPosition=new Vector2(x,-y);rt.sizeDelta=new Vector2(w,h);rt.localScale=Vector3.one;
        if(parent==content)rt.gameObject.AddComponent<CanvasGroup>();
        return rt;
    }
    Button Button(string text,float x,float y,float w,float h,Action action,bool selected=false)
    {
        bool primary=text=="下一题" || text=="提交" || text=="继续" || text=="开始正念";
        var rt=Grid(primary?"Button/Buttons/Primary/Primary Medium Button":"Button/Buttons/Secondary/Secondary Medium Button",content,x,y,w,h);
        rt.name="Button "+text;
        foreach(Transform child in rt)child.gameObject.SetActive(false);
        var image=rt.GetComponent<Image>();image.color=Color.white;image.raycastTarget=true;
        var b=rt.GetComponent<Button>();b.onClick=new Button.ButtonClickedEvent();b.targetGraphic=image;
        var colors=b.colors;colors.normalColor=(primary || selected)?new Color(.05f,.57f,.63f,1):new Color(.17f,.22f,.27f,1);
        colors.highlightedColor=primary?new Color(.12f,.76f,.8f):new Color(.28f,.38f,.43f);
        colors.pressedColor=new Color(.04f,.4f,.46f);colors.selectedColor=colors.normalColor;
        colors.disabledColor=new Color(.16f,.19f,.22f,.55f);b.colors=colors;
        b.navigation=new Navigation{mode=Navigation.Mode.None};
        var label=Label(text,12,0,w-24,h,26,rt);label.alignment=TextAnchor.MiddleCenter;
        b.onClick.AddListener(()=>action());return b;
    }
    void Radio(string text,float x,float y,float w,Action action,bool selected,bool settling,bool wrapLabel)
    {
        var rt=Grid("Radio Group/Radio Button",content,x,y,w,wrapLabel?132:112);rt.name="Button "+text;
        var toggle=rt.GetComponentInChildren<Toggle>();
        toggle.onValueChanged=new Toggle.ToggleEvent();toggle.group=null;
        var outline=(Image)toggle.targetGraphic;var dot=(Image)toggle.graphic;
        // Keep the official Toggle and radio sprite; enlarge its hit area independently.
        foreach(var graphic in rt.GetComponentsInChildren<Graphic>(true))graphic.gameObject.SetActive(false);
        toggle.gameObject.SetActive(true);
        var hit=(RectTransform)toggle.transform;hit.SetParent(rt,false);
        hit.anchorMin=Vector2.zero;hit.anchorMax=Vector2.one;hit.offsetMin=hit.offsetMax=Vector2.zero;
        var target=toggle.gameObject.AddComponent<Image>();target.color=Color.clear;target.raycastTarget=true;
        outline.gameObject.SetActive(false);
        var ring=Box("Radio ring",hit,0,0,42,42).gameObject.AddComponent<RoundedPanel>();ring.radius=22;ring.borderWidth=3;
        ring.color=Color.clear;ring.borderColor=selected && !settling?Cyan:new Color(.62f,.69f,.74f);ring.raycastTarget=false;
        var rr=ring.rectTransform;rr.anchorMin=rr.anchorMax=rr.pivot=new Vector2(.5f,.5f);rr.anchoredPosition=new Vector2(0,wrapLabel?-42:-18);rr.sizeDelta=new Vector2(42,42);
        dot.transform.SetParent(rr,false);dot.color=Cyan;dot.raycastTarget=false;
        dot.rectTransform.anchorMin=dot.rectTransform.anchorMax=dot.rectTransform.pivot=new Vector2(.5f,.5f);
        dot.rectTransform.anchoredPosition=Vector2.zero;dot.rectTransform.sizeDelta=new Vector2(24,24);
        dot.gameObject.SetActive(!settling);
        // E uses displacement alone; other groups retain the ordinary selected dot.
        toggle.graphic=settling?null:dot;
        toggle.targetGraphic=target;toggle.transition=Selectable.Transition.None;
        toggle.navigation=new Navigation{mode=Navigation.Mode.None};toggle.SetIsOnWithoutNotify(selected);
        var number=Label(text,0,0,w,wrapLabel?84:40,wrapLabel?24:30,rt);
        number.alignment=TextAnchor.MiddleCenter;
        if(wrapLabel) {
            number.resizeTextForBestFit=true;
            number.resizeTextMinSize=18;
            number.resizeTextMaxSize=24;
        } else number.verticalOverflow=VerticalWrapMode.Overflow;
        optionRects.Add(rt);
        if(settling)rt.anchoredPosition3D=new Vector3(x,-y-(selected?ChoiceSink:0f),selected?0f:-ChoiceSink);
        radioStates.Add(on=>{
            toggle.SetIsOnWithoutNotify(on);
            if(settling)rt.anchoredPosition3D=new Vector3(x,-y-(on?ChoiceSink:0f),on?0f:-ChoiceSink);
            else {ring.borderColor=on?Cyan:new Color(.62f,.69f,.74f);ring.SetVerticesDirty();}
        });
        toggle.onValueChanged.AddListener(value=>{
            // A selected radio stays selected; changing another option updates the group in place.
            if(!value) {toggle.SetIsOnWithoutNotify(true);return;}
            action();
        });
    }
    void Header()
    {
        Label("问卷",72,32,250,48,30);
        var accent=Box("Title accent",content,48,42,8,28).gameObject.AddComponent<RoundedPanel>();
        accent.color=Cyan;accent.borderWidth=0;accent.raycastTarget=false;
        var progress=Grid("Progress/Progress Bar",content,760,49,220,12).GetComponent<Slider>();
        progress.transition=Selectable.Transition.None;progress.interactable=false;
        progress.minValue=0;progress.maxValue=scores.Length;progress.SetValueWithoutNotify(index+1);
        foreach(var image in progress.GetComponentsInChildren<Image>())image.color=image.transform==progress.fillRect?Cyan:new Color(.27f,.34f,.4f);
        Label($"{index+1:00} / {scores.Length:00}",994,32,100,48,20);
    }
    void Draw()
    {
        if(choiceSettling!=null) {StopCoroutine(choiceSettling);choiceSettling=null;}
        radioStates.Clear();optionRects.Clear();
        // Navigation survives page changes so its tint and pointer state do not restart.
        bool showNavigation=!submitted && !showingEvaluationNotice && !showingSectionNotice;
        if(previousButton)previousButton.gameObject.SetActive(showNavigation);
        if(nextButton)nextButton.gameObject.SetActive(showNavigation);
        foreach(Transform child in content) {
            if((previousButton && child==previousButton.transform) || (nextButton && child==nextButton.transform))continue;
            child.gameObject.SetActive(false);Destroy(child.gameObject);
        }
        if(submitted) {
            Label(completionMessage,48,200,1004,100,38).alignment=TextAnchor.MiddleCenter;
            if(completionAction!=null)Button(completionButton,590,528,300,64,()=>completionAction());
            return;
        }
        if(showingSectionNotice) {
            Label(Content.questionnaireQuestions[index].instructionBefore,
                90,185,920,250,34).alignment=TextAnchor.MiddleCenter;
            if(index>0)Button("上一题",210,528,300,64,()=>{showingSectionNotice=false;index--;Draw();});
            Button("继续",590,528,300,64,()=>{showingSectionNotice=false;Draw();});
            return;
        }
        if(showingEvaluationNotice) {
            Label("恭喜你完成了问卷，请结合刚刚你对问卷出现以及填写问卷的感受进行问卷评估。",
                90,185,920,250,34).alignment=TextAnchor.MiddleCenter;
            Button("继续",822,536,230,54,()=>{showingEvaluationNotice=false;index++;Draw();});
            return;
        }
        Header();
        var q=Content.questionnaireQuestions[index];
        var question=Label(q.question,48,134,1004,128,34);
        question.alignment=TextAnchor.MiddleCenter;
        question.resizeTextForBestFit=true;question.resizeTextMinSize=24;question.resizeTextMaxSize=34;
        if(q.choicesType==ChoicesType.Single || q.choicesType==ChoicesType.Multiple) {
            bool seven=q.choicesType==ChoicesType.Single && q.choiceLabels.SequenceEqual(Enumerable.Range(1,7).Select(n=>n.ToString()));
            bool four=q.choicesType==ChoicesType.Single && q.choiceLabels.SequenceEqual(new[]{"0 无","1 轻微","2 中等","3 严重"});
            bool five=q.choicesType==ChoicesType.Single && q.choiceLabels.Count==5 &&
                q.choiceLabels.Select((label,i)=>label.StartsWith((i+1)+" ")).All(value=>value);
            bool labeledRating=q.choicesType==ChoicesType.Single && (q.choiceLabels.Count is 3 or 4 or 7) &&
                q.choiceLabels.Select((label,i)=>label.StartsWith(((int)q.minScore+i)+" ")).All(value=>value);
            bool rating=seven || four || five || labeledRating;
            bool wrapLabel=labeledRating && !four;
            float row=Mathf.Min(62,240f/Mathf.Max(1,q.choiceLabels.Count));
            for(int i=0;i<q.choiceLabels.Count;i++) {
                int option=i;bool on=choices[index].Contains(i);
                bool settling=useSettlingFeedback;
                float width=rating?(1004-(q.choiceLabels.Count-1)*14)/q.choiceLabels.Count:1004;
                Action choose=()=>{
                        bool wasSelected=choices[index].Contains(option);
                        if(wasSelected && q.choicesType==ChoicesType.Single)return;
                        if(q.choicesType==ChoicesType.Single)choices[index].Clear();
                        if(wasSelected && q.choicesType==ChoicesType.Multiple)choices[index].Remove(option);else choices[index].Add(option);
                        answered[index]=choices[index].Count>0;skipped[index]=false;
                        {
                            if(choiceSettling!=null) {StopCoroutine(choiceSettling);choiceSettling=null;}
                            for(int n=0;n<radioStates.Count;n++)radioStates[n](choices[index].Contains(n));
                            status.text=answered[index]?"已选择，可以继续。":"请选择后继续。";
                        }
                        if(settling && choices[index].Contains(option)) {
                            choiceSettling=StartCoroutine(SettleChoice(optionRects[option]));
                        }
                    };
                if(rating)Radio(q.choiceLabels[i],48+i*(width+14),wrapLabel?278:286,width,choose,on,settling,wrapLabel);
                else {
                    float y=260+i*row;
                    string label=q.choiceLabels[i];
                    var button=Button(settling?label:(on?"[x] ":"[ ] ")+label,48,y,width,row-6,choose,on && !settling);
                    if(settling)button.transition=Selectable.Transition.None;
                    var rect=(RectTransform)button.transform;optionRects.Add(rect);
                    var text=button.GetComponentInChildren<Text>();
                    Action<bool> state=value=>{
                        if(settling)rect.anchoredPosition3D=new Vector3(48,-y-(value?ChoiceSink:0f),value?0f:-ChoiceSink);
                        else {
                            text.text=(value?"[x] ":"[ ] ")+label;
                            var colors=button.colors;
                            colors.normalColor=value?new Color(.05f,.57f,.63f,1):new Color(.17f,.22f,.27f,1);
                            colors.selectedColor=colors.normalColor;button.colors=colors;
                        }
                    };
                    radioStates.Add(state);state(on);
                }
            }
            if(seven) {
                Label(q.labelForMinScore,78,411,490,48,22);
                Label(q.labelForMaxScore,532,411,490,48,22).alignment=TextAnchor.MiddleRight;
            }
        } else if(q.choicesType==ChoicesType.Slider) {
            Label(q.labelForMinScore,48,260,490,48,22);
            Label(q.labelForMaxScore,562,260,490,48,22).alignment=TextAnchor.MiddleRight;
            var rt=Box("Slider",content,68,320,964,64);
            var hit=rt.gameObject.AddComponent<Image>();hit.color=Color.clear;hit.raycastTarget=true;
            var slider=rt.gameObject.AddComponent<Slider>();
            var bg=Box("Track",rt,0,26,964,12).gameObject.AddComponent<Image>();bg.color=new Color(.49f,.62f,.53f);
            var area=Box("Handle Area",rt,16,12,932,40);var handle=Box("Handle",area,0,0,24,0);
            var image=handle.gameObject.AddComponent<RoundedPanel>();image.color=new Color(.25f,.46f,.36f);
            slider.handleRect=handle;slider.targetGraphic=image;slider.direction=Slider.Direction.LeftToRight;
            slider.minValue=q.minScore;slider.maxValue=q.maxScore;slider.wholeNumbers=q.wholeNumber;slider.SetValueWithoutNotify(scores[index]);
            var value=Label(answered[index]?scores[index].ToString("0.##"):"请点击或拖动滑条选择数值",48,395,650,48,25);
            Action recordValue=()=>{scores[index]=slider.value;answered[index]=true;skipped[index]=false;value.text=slider.value.ToString("0.##");if(status)status.text="已选择，可以继续。";};
            slider.onValueChanged.AddListener(v=>recordValue());
            var pointerDown=new EventTrigger.Entry {eventID=EventTriggerType.PointerDown};
            pointerDown.callback.AddListener(e=>{if(e is PointerEventData pointer && pointer.button==PointerEventData.InputButton.Left)recordValue();});
            rt.gameObject.AddComponent<EventTrigger>().triggers.Add(pointerDown);
        }
        status=Label(answered[index]?"已选择，可以继续。":"请选择后继续。",48,464,1004,36,21);
        if(!previousButton) {
            previousButton=Button("上一题",210,528,300,64,()=>{
                if(!string.IsNullOrEmpty(Content.questionnaireQuestions[index].instructionBefore))showingSectionNotice=true;
                else index--;
                Draw();
            });
            var colors=previousButton.colors;colors.fadeDuration=0;previousButton.colors=colors;
        }
        previousButton.interactable=index>0;
        if(q.canSkipQuestion)Button("跳过",915,536,130,48,()=>{skipped[index]=true;Advance();});
        if(!nextButton) {
            nextButton=Button("下一题",590,528,300,64,()=>{
                if(!answered[index]) {status.text="请先选择一个答案。";return;}
                skipped[index]=false;Advance();
            });
            var colors=nextButton.colors;colors.fadeDuration=0;nextButton.colors=colors;
            nextButtonLabel=nextButton.GetComponentInChildren<Text>();
        }
        nextButtonLabel.text=index==scores.Length-1?"提交":"下一题";
    }

    IEnumerator SettleChoice(RectTransform choice)
    {
        Vector3 end=choice.anchoredPosition3D, start=end+new Vector3(0,ChoiceSink,-ChoiceSink);
        double began=Time.realtimeSinceStartupAsDouble;
        while(choice && choice.gameObject.activeSelf) {
            float time=Mathf.Clamp01((float)((Time.realtimeSinceStartupAsDouble-began)/.45));
            choice.anchoredPosition3D=Vector3.LerpUnclamped(start,end,SettlingEase(time));
            if(time>=1f)yield break;
            yield return null;
        }
    }
    // CSS cubic-bezier(.22,.61,.36,1), inverted on x to match the reference timing.
    static float SettlingEase(float time)
    {
        if(time<=0f || time>=1f)return time;
        float low=0f,high=1f;
        for(int i=0;i<16;i++) {
            float t=(low+high)/2f,s=1f-t;
            float x=3f*s*s*t*.22f+3f*s*t*t*.36f+t*t*t;
            if(x<time)low=t;else high=t;
        }
        float u=(low+high)/2f,v=1f-u;
        return 3f*v*v*u*.61f+3f*v*u*u+u*u*u;
    }
    void Advance()
    {
        if(index==scores.Length-1)Submit();
        else if(index+1==Mathf.Max(1,Content.evaluationNoticeAfterQuestion) && Content.showEvaluationNoticeAfterQuestionTwo) {showingEvaluationNotice=true;Draw();}
        else {index++;showingSectionNotice=!string.IsNullOrEmpty(Content.questionnaireQuestions[index].instructionBefore);Draw();}
    }
    static string Csv(string v)=>"\""+(v??"").Replace("\"","\"\"")+"\"";
    void Submit()
    {
        var csv=new StringBuilder("question,answer,skipped\r\n");
        for(int i=0;i<scores.Length;i++) {
            var q=Content.questionnaireQuestions[i];
            string answer=skipped[i]?"":q.choicesType==ChoicesType.Slider?scores[i].ToString(System.Globalization.CultureInfo.InvariantCulture):string.Join("; ",choices[i].OrderBy(x=>x).Select(x=>q.choiceLabels[x]));
            csv.AppendLine($"{Csv(q.question)},{Csv(answer)},{skipped[i]}");
        }
        try {
            Directory.CreateDirectory(ResponseDirectory);
            string path=Path.Combine(ResponseDirectory,Content.name+"_"+DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff")+"_"+Guid.NewGuid().ToString("N")+".csv");
            File.WriteAllText(path,csv.ToString(),new UTF8Encoding(true)); Debug.Log("Questionnaire saved: "+path);
            submitted=true; Draw();Submitted?.Invoke();
        } catch(Exception e) { status.text="保存失败，答案已保留，请再次提交。";Debug.LogException(e); }
    }
}
