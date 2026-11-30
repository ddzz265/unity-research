using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.ProBuilder;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.UI;

public static class PretestLabBuilder
{
    public const string ScenePath="Assets/Scenes/Serene_Night_PretestLab.unity";
    const string Root="Assets/SereneNightPretest";
    const string Output="D:/Codexput/2026-11-17/probuilder-xr-2/outputs";
    static Font font;
    static Transform room;
    static Material wall,floor,white,trim;
    static readonly Color Ink=new Color(.24f,.34f,.40f);

    [MenuItem("Serene Night/Create Common Pretest Lab")]
    public static void Build()
    {
        if(File.Exists(ScenePath))throw new InvalidOperationException("Lab already exists; refusing to overwrite edits.");
        var source=EditorSceneManager.OpenScene(ExperimentSceneSetup.ScenePath,OpenSceneMode.Single);
        var head=Camera.main;
        var bridge=UnityEngine.Object.FindAnyObjectByType<SpatialControllerRays>();
        var events=UnityEngine.Object.FindAnyObjectByType<EventSystem>();
        var manager=UnityEngine.Object.FindAnyObjectByType<XRInteractionManager>();
        var questionnaire=UnityEngine.Object.FindAnyObjectByType<QuestionnaireView>();
        if(!head || !bridge || !events || !manager || !questionnaire)throw new Exception("Existing XR/questionnaire rig incomplete.");
        font=questionnaire.font;
        var lab=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
        SceneManager.SetActiveScene(lab);
        // Move existing configured objects in memory; never save the source scene.
        var headRoot=PrefabUtility.GetOutermostPrefabInstanceRoot(head.gameObject);
        if(headRoot)PrefabUtility.UnpackPrefabInstance(headRoot,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
        head.transform.SetParent(null,true);
        SceneManager.MoveGameObjectToScene(head.gameObject,lab);
        var origin=new GameObject("XR Origin - preserved tracking").transform;
        head.transform.SetParent(origin,false);
        head.transform.localPosition=new Vector3(0,1.6f,-1.8f);
        head.transform.localRotation=Quaternion.identity;
        foreach(var b in head.GetComponents<MonoBehaviour>())
            if(b.GetType().Namespace=="IdyllicFantasyNature")b.enabled=false;
        foreach(var obj in new[]{bridge.gameObject,events.gameObject,manager.gameObject,questionnaire.gameObject})
            SceneManager.MoveGameObjectToScene(obj,lab);
        bridge.trackingOrigin=origin;
        var rig=bridge.GetComponent<VisionExperimentRig>();
        rig.desktopControls=Array.Empty<Behaviour>();
        questionnaire.showOnStart=false;
        questionnaire.gameObject.name="Questionnaire - preserved, inactive reservation";
        questionnaire.gameObject.SetActive(false);
        EditorSceneManager.CloseScene(source,true);

        Directory.CreateDirectory(Root+"/Materials");
        wall=Mat("BlueGrey Walls",new Color(.70f,.79f,.83f));
        floor=Mat("Soft Grey Floor",new Color(.52f,.62f,.67f));
        white=Mat("Cool Porcelain",new Color(.87f,.91f,.92f));
        trim=Mat("Muted Blue Trim",new Color(.40f,.55f,.63f));
        room=new GameObject("Pretest Laboratory - ProBuilder editable geometry").transform;
        Box("Floor",new Vector3(0,-.10f,0),new Vector3(6.3f,.2f,6.3f),floor);
        Box("Back Wall",new Vector3(0,1.6f,3.1f),new Vector3(6.3f,3.2f,.2f),wall);
        Box("Left Wall",new Vector3(-3.1f,1.6f,0),new Vector3(.2f,3.2f,6.3f),wall);
        Box("Right Wall",new Vector3(3.1f,1.6f,0),new Vector3(.2f,3.2f,6.3f),wall);
        Box("Rear Wall",new Vector3(0,1.6f,-3.1f),new Vector3(6.3f,3.2f,.2f),wall);
        Box("Ceiling",new Vector3(0,3.3f,0),new Vector3(6.3f,.2f,6.3f),white);
        Box("Back Skirting",new Vector3(0,.07f,2.98f),new Vector3(6,.14f,.04f),trim);
        Box("Left Skirting",new Vector3(-2.98f,.07f,0),new Vector3(.04f,.14f,6),trim);
        Box("Right Skirting",new Vector3(2.98f,.07f,0),new Vector3(.04f,.14f,6),trim);
        Box("Reserved Questionnaire Backing",new Vector3(0,1.92f,2.96f),new Vector3(3.1f,1.45f,.06f),white);
        Box("Console Top",new Vector3(0,.70f,2.65f),new Vector3(3.65f,.09f,.55f),white);
        Box("Console Base",new Vector3(0,.33f,2.80f),new Vector3(3.2f,.66f,.23f),wall);
        Box("Side Bench Seat",new Vector3(-2.65f,.46f,-.1f),new Vector3(.55f,.1f,1.8f),white);
        Box("Side Bench Base",new Vector3(-2.65f,.21f,-.1f),new Vector3(.4f,.42f,1.6f),wall);
        for(int i=0;i<3;i++)Box("Side Wall Inset "+i,new Vector3(2.975f,1.8f,-1.5f+i*1.5f),new Vector3(.025f,1.6f,.72f),white);
        var lamp=Mat("Diffuse Ceiling Light",new Color(.91f,.96f,1));
        lamp.EnableKeyword("_EMISSION");lamp.SetColor("_EmissionColor",new Color(.75f,.84f,.90f));
        Box("Ceiling Diffuser",new Vector3(0,3.18f,0),new Vector3(2.3f,.03f,1.5f),lamp);
        var light=new GameObject("Soft Static Room Light").AddComponent<Light>();
        light.type=LightType.Directional;light.color=new Color(.94f,.97f,1);light.intensity=.85f;
        light.shadows=LightShadows.None;light.transform.rotation=Quaternion.Euler(55,-25,0);
        AddInteriorLight();
        RenderSettings.skybox=null;RenderSettings.fog=false;
        RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.73f,.79f,.84f);
        head.clearFlags=CameraClearFlags.SolidColor;head.backgroundColor=new Color(.70f,.79f,.83f);

        var anchor=new GameObject("Questionnaire Position - reserved 2m in front of participant");
        anchor.transform.position=new Vector3(0,1.6f,.2f);
        var canvas=CanvasAt("Lab Information",new Vector3(0,1.72f,2.90f),new Vector2(1800,1400));
        TextAt(canvas,"PRETEST  /  LAB 01",new Vector2(0,560),new Vector2(1650,80),42,Ink);
        TextAt(canvas,"前测实验室",new Vector2(0,450),new Vector2(1500,100),65,Ink);
        TextAt(canvas,"问卷预留区",new Vector2(0,250),new Vector2(1450,150),65,Ink);
        TextAt(canvas,"请等待研究者指引",new Vector2(0,100),new Vector2(1450,100),34,Ink);
        EditorSceneManager.SaveScene(lab,ScenePath);
        EditorBuildSettings.scenes=new[]{new EditorBuildSettingsScene(ScenePath,true)}.Concat(EditorBuildSettings.scenes.Where(s=>s.path!=ScenePath)).ToArray();
        AssetDatabase.SaveAssets();
        ValidateAndPreview();
    }

    static Material Mat(string name,Color color) {
        var m=new Material(Shader.Find("Universal Render Pipeline/Lit"));m.name=name;m.color=color;m.SetFloat("_Smoothness",.12f);
        AssetDatabase.CreateAsset(m,Root+"/Materials/"+name+".mat");return m;
    }
    static void Box(string name,Vector3 position,Vector3 size,Material material) {
        var mesh=ShapeGenerator.GenerateCube(PivotLocation.Center,size);mesh.name=name;
        mesh.transform.SetParent(room,false);mesh.transform.position=position;
        mesh.GetComponent<MeshRenderer>().sharedMaterial=material;
        mesh.ToMesh();mesh.Refresh();
        if(!mesh.GetComponent<Collider>())mesh.gameObject.AddComponent<BoxCollider>();
    }
    static RectTransform CanvasAt(string name,Vector3 position,Vector2 size) {
        var go=new GameObject(name,typeof(RectTransform),typeof(Canvas),typeof(TrackedDeviceGraphicRaycaster));
        go.layer=LayerMask.NameToLayer("UI");var c=go.GetComponent<Canvas>();c.renderMode=RenderMode.WorldSpace;c.worldCamera=Camera.main;
        var rect=go.GetComponent<RectTransform>();rect.sizeDelta=size;rect.position=position;rect.localScale=Vector3.one*.002f;return rect;
    }
    static Text TextAt(Transform parent,string value,Vector2 pos,Vector2 size,int fontSize,Color color) {
        var go=new GameObject(value,typeof(RectTransform),typeof(Text));go.transform.SetParent(parent,false);
        var rect=go.GetComponent<RectTransform>();rect.sizeDelta=size;rect.anchoredPosition=pos;
        var t=go.GetComponent<Text>();t.text=value;t.font=font;t.fontSize=fontSize;t.color=color;t.alignment=TextAnchor.MiddleCenter;t.raycastTarget=false;return t;
    }
    static void AddInteriorLight() {
        var light=new GameObject("Interior Diffuse Fill").AddComponent<Light>();
        light.type=LightType.Point;light.transform.position=new Vector3(0,2.65f,.4f);
        light.color=new Color(.95f,.98f,1);light.intensity=2;light.range=8;light.shadows=LightShadows.None;
    }
    public static void RefineLighting() {
        EditorSceneManager.OpenScene(ScenePath);
        GameObject.Find("Soft Static Room Light").GetComponent<Light>().shadows=LightShadows.None;
        if(!GameObject.Find("Interior Diffuse Fill"))AddInteriorLight();
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());ValidateAndPreview();
    }
    public static void OpenForReview() {
        EditorSceneManager.OpenScene(ScenePath);
        EditorApplication.ExecuteMenuItem("Window/General/Game");
    }
    public static void ValidateAndPreview() {
        if(SceneManager.GetActiveScene().path!=ScenePath)EditorSceneManager.OpenScene(ScenePath);
        var cameras=UnityEngine.Object.FindObjectsByType<Camera>();
        if(cameras.Length!=1 || UnityEngine.Object.FindAnyObjectByType<Button>(FindObjectsInactive.Include) ||
            UnityEngine.Object.FindAnyObjectByType<PretestTherapyEntrance>(FindObjectsInactive.Include))
            throw new Exception("The common lab must have one camera and no therapy selection controls.");
        foreach(var scene in new[]{"Serene_Night_Experiment","Serene_Night_Exposure","Serene_Night_Music"})
            if(!EditorBuildSettings.scenes.Any(s=>s.enabled && Path.GetFileNameWithoutExtension(s.path)==scene))throw new Exception("Missing therapy build entry.");
        int count=UnityEngine.Object.FindObjectsByType<ProBuilderMesh>().Length;
        if(count<15)throw new Exception("Expected editable ProBuilder room geometry.");
        Canvas.ForceUpdateCanvases();
        var camera=Camera.main;var rt=new RenderTexture(1600,1000,24);camera.targetTexture=rt;camera.Render();
        RenderTexture.active=rt;var image=new Texture2D(1600,1000,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1600,1000),0,0);image.Apply();
        File.WriteAllBytes(Output+"/PretestLab-preview.png",image.EncodeToPNG());
        camera.targetTexture=null;RenderTexture.active=null;rt.Release();UnityEngine.Object.DestroyImmediate(rt);UnityEngine.Object.DestroyImmediate(image);
        File.WriteAllText(Output+"/validation.txt","Lab validation passed. Editable ProBuilder meshes: "+count+". One camera, no therapy selection controls, all therapy scenes enabled. Existing questionnaire kept inactive.\n");
        Debug.Log("PRETEST_LAB_VALIDATION_OK meshes="+count);
    }
}
