using UnityEngine;
using SanXingDui.Dig;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 土层子网格探针（手动使用，平时不要挂在场景里）。
    ///
    /// 三种土的渲染方式
    ///   普通土   -> 土层网格 submesh 0，材质 SoilLayer_AutoMat（棕色）
    ///   保护土   -> 土层网格 submesh 1，材质 SoilLayer_ProtectMat（深褐）
    ///   浮土     -> Artifact/Overburden 那层独立模型（浅色）
    ///
    /// 挂到任意空物体进 Play，会每秒打印一次：
    ///   三角1 应该 > 0（就是保护土占的三角形数）
    ///   如果三角1 一直是 0，说明保护土标记没生效，或 _dirtyTris 没触发重建
    /// </summary>
    public class TakeShot : MonoBehaviour
    {
        float _t;
        int _n;

        void Update()
        {
            _t += Time.deltaTime;
            if (_t < 1f) return;
            _t = 0f;

            var soil = FindObjectOfType<SoilLayer>();
            var mf = soil != null ? soil.GetComponent<MeshFilter>() : null;
            var mesh = mf != null ? mf.sharedMesh : null;
            if (mesh == null) return;

            int subs = mesh.subMeshCount;
            int t0 = subs > 0 ? mesh.GetTriangles(0).Length : 0;
            int t1 = subs > 1 ? mesh.GetTriangles(1).Length : 0;

            Debug.Log($"[土层探针] 子网格={subs} 普通土三角={t0} 保护土三角={t1} 保护土格数={soil.LooseCount}");

            _n++;
            if (_n >= 5) enabled = false;
        }
    }
}
