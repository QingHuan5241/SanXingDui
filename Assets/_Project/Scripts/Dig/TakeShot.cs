using System.IO;
using UnityEngine;
using SanXingDui.Dig;

namespace SanXingDui.Dig
{
    /// <summary>临时：拍土层俯视图（只隐藏器物本体和浮土模型，保留保护土标记）。</summary>
    public class TakeShot : MonoBehaviour
    {
        void Start() { Shot(); }

        void Shot()
        {
            var soil = FindObjectOfType<SoilLayer>();
            var arts = ArtifactRegistry.All;
            Vector3 c = arts.Count > 0
                ? new Vector3(arts[0].transform.position.x, 0f, arts[0].transform.position.z)
                : new Vector3(1.6f, 0f, 1.6f);

            var hidden = new System.Collections.Generic.List<GameObject>();
            for (int i = 0; i < arts.Count; i++)
            {
                if (arts[i] == null) continue;
                foreach (var nm in new[] { "Visual", "Overburden" })
                {
                    var t = arts[i].transform.Find(nm);
                    if (t != null && t.gameObject.activeSelf)
                    {
                        hidden.Add(t.gameObject);
                        t.gameObject.SetActive(false);
                    }
                }
            }

            var go = new GameObject("~ShotCam");
            var cam = go.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 0.5f;
            cam.transform.position = c + new Vector3(0f, 2f, 0f);
            cam.transform.LookAt(c);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.05f, 0.06f, 0.08f);

            const int W = 600, H = 600;
            var rt = new RenderTexture(W, H, 24);
            cam.targetTexture = rt;
            cam.Render();

            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = null;

            var center = tex.GetPixel(W / 2, H / 2);
            var corner = tex.GetPixel(10, 10);
            Debug.Log($"[SHOT] 中心={center} 角落={corner} IsLoose={soil.IsLooseAt(c)}");

            string path = Path.Combine(
                Directory.GetParent(Application.dataPath).FullName, "trench-shot.png");
            File.WriteAllBytes(path, tex.EncodeToPNG());

            for (int i = 0; i < hidden.Count; i++) hidden[i].SetActive(true);

            cam.targetTexture = null;
            Destroy(rt);
            Destroy(tex);
            Destroy(go);
        }
    }
}
