using UnityEngine;
using UnityEngine.UI;

namespace CivilXR
{
    public sealed class Panel
    {
        readonly Text info;
        readonly RectTransform root;
        public Panel(Camera camera,bool live)
        {
            var go=new GameObject("CivilXR panel",typeof(RectTransform),typeof(Canvas),typeof(Image));
            root=go.GetComponent<RectTransform>();
            var canvas=go.GetComponent<Canvas>();
            canvas.renderMode=RenderMode.WorldSpace;canvas.worldCamera=camera;
            root.SetParent(camera.transform,false);
            root.sizeDelta=new Vector2(680,674);
            root.localScale=Vector3.one*(live?.00059f:.00063f);
            root.localPosition=live?new Vector3(-.42f,.075f,1.05f):new Vector3(-.54f,.045f,1.03f);
            root.localRotation=Quaternion.Euler(0,live?-18:0,0);
            go.GetComponent<Image>().color=new Color(.012f,.037f,.065f,.91f);
            var label=new GameObject("Readout",typeof(RectTransform),typeof(Text));
            info=label.GetComponent<Text>();
            info.rectTransform.SetParent(root,false);
            info.rectTransform.sizeDelta=new Vector2(636,642);
            info.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            info.fontSize=23;info.lineSpacing=1.02f;info.supportRichText=true;
            info.horizontalOverflow=HorizontalWrapMode.Wrap;info.verticalOverflow=VerticalWrapMode.Truncate;
        }
        public void Show(string message){info.text=message;}
        public void Toggle(){root.gameObject.SetActive(!root.gameObject.activeSelf);}
    }
}
