using UnityEngine;

namespace SanXingDui.Dig
{
    /// <summary>
    /// 程序化生成「不规则块状」网格，用来做文物和浮土的占位模型。
    ///
    /// 为什么不用 Unity 自带的球/方块
    ///   考古出土物不会是规则几何体。用带噪声的变形球，
    ///   轮廓不规则、每次播种可复现，而且不需要外部模型资源。
    ///
    /// 为什么不用 PerlinNoise
    ///   Mathf.PerlinNoise 是二维的，映射到球面会在经纬接缝处断开。
    ///   这里用自带的三维值噪声，方向连续，不会出现接缝。
    /// </summary>
    public static class ArtifactShape
    {
        /// <summary>
        /// 生成一个带噪声起伏的椭球块。
        /// </summary>
        /// <param name="radius">三个半轴长度（米）</param>
        /// <param name="seed">随机种子，同种子同形状</param>
        /// <param name="lumpiness">起伏强度，0 = 光滑椭球，1 = 很崎岖</param>
        /// <param name="meridians">经线数（越大越细）</param>
        /// <param name="parallels">纬线数</param>
        public static Mesh BuildBlob(Vector3 radius, int seed, float lumpiness,
                                     int meridians = 20, int parallels = 14)
        {
            meridians = Mathf.Clamp(meridians, 6, 64);
            parallels = Mathf.Clamp(parallels, 4, 48);
            lumpiness = Mathf.Clamp01(lumpiness);

            int cols = meridians;
            int rows = parallels;
            int vcount = cols * (rows + 1);

            var verts = new Vector3[vcount];
            var uvs = new Vector2[vcount];

            float s = seed * 0.0173f + 3.1f;

            for (int r = 0; r <= rows; r++)
            {
                float v = (float)r / rows;
                float phi = v * Mathf.PI;            // 0..π 从北极到南极
                float sy = Mathf.Cos(phi);
                float sr = Mathf.Sin(phi);

                for (int c = 0; c < cols; c++)
                {
                    float u = (float)c / cols;
                    float theta = u * Mathf.PI * 2f;
                    Vector3 dir = new Vector3(Mathf.Sin(theta) * sr, sy, Mathf.Cos(theta) * sr);

                    // 三倍频噪声叠加，大起伏 + 小细节
                    float n = 0f;
                    n += Noise3(dir.x * 1.7f + s, dir.y * 1.7f, dir.z * 1.7f) * 0.60f;
                    n += Noise3(dir.x * 3.9f - s, dir.y * 3.9f, dir.z * 3.9f) * 0.28f;
                    n += Noise3(dir.x * 8.1f + s, dir.y * 8.1f, dir.z * 8.1f) * 0.12f;

                    // 从 [0,1] 映射到 [1-lump, 1+lump]
                    float k = 1f + (n - 0.5f) * 2f * lumpiness;

                    int idx = r * cols + c;
                    verts[idx] = new Vector3(dir.x * radius.x * k,
                                             dir.y * radius.y * k,
                                             dir.z * radius.z * k);
                    uvs[idx] = new Vector2(u, v);
                }
            }

            // 三角形
            var tris = new int[cols * rows * 6];
            int t = 0;
            for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
            {
                int c1 = (c + 1) % cols;
                int a = r * cols + c;
                int b = r * cols + c1;
                int d = (r + 1) * cols + c;
                int e = (r + 1) * cols + c1;

                // 两极退化三角形跳过
                if (r != 0)
                {
                    tris[t++] = a; tris[t++] = d; tris[t++] = b;
                }
                if (r != rows - 1)
                {
                    tris[t++] = b; tris[t++] = d; tris[t++] = e;
                }
            }

            // 去掉未填满的尾巴
            if (t < tris.Length)
            {
                var trimmed = new int[t];
                System.Array.Copy(tris, trimmed, t);
                tris = trimmed;
            }

            var mesh = new Mesh { name = $"ArtifactBlob_{seed}" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            // 绕序自检：法线应该朝外。
            // 如果参数化方向反了，法线会朝内，物体在光照下会变成一团黑。
            // 这里用「法线和顶点方向的平均点积」判断，负值就整体翻面。
            FlipIfInsideOut(mesh);

            return mesh;
        }

        static void FlipIfInsideOut(Mesh mesh)
        {
            var normals = mesh.normals;
            var verts = mesh.vertices;
            if (normals == null || verts == null || normals.Length != verts.Length) return;

            float sum = 0f;
            for (int i = 0; i < verts.Length; i++)
                sum += Vector3.Dot(normals[i], verts[i]);

            if (sum >= 0f) return;

            var tris = mesh.triangles;
            for (int i = 0; i < tris.Length; i += 3)
            {
                int t = tris[i];
                tris[i] = tris[i + 2];
                tris[i + 2] = t;
            }
            mesh.triangles = tris;
            mesh.RecalculateNormals();
        }

        // ---------- 三维值噪声 ----------
        static float Hash(int x, int y, int z, int seed)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + z * 1274126177 + seed * 144665;
                h = (h ^ (h >> 13)) * 1274126177;
                h ^= h >> 16;
                return (h & 0x7FFFFFFF) / (float)0x7FFFFFFF;
            }
        }

        static float Fade(float t) => t * t * (3f - 2f * t);

        /// <summary>三线性插值的值噪声，返回 0..1。</summary>
        public static float Noise3(float x, float y, float z, int seed = 0)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y), zi = Mathf.FloorToInt(z);
            float xf = x - xi, yf = y - yi, zf = z - zi;
            float u = Fade(xf), v = Fade(yf), w = Fade(zf);

            float c000 = Hash(xi, yi, zi, seed);
            float c100 = Hash(xi + 1, yi, zi, seed);
            float c010 = Hash(xi, yi + 1, zi, seed);
            float c110 = Hash(xi + 1, yi + 1, zi, seed);
            float c001 = Hash(xi, yi, zi + 1, seed);
            float c101 = Hash(xi + 1, yi, zi + 1, seed);
            float c011 = Hash(xi, yi + 1, zi + 1, seed);
            float c111 = Hash(xi + 1, yi + 1, zi + 1, seed);

            float x00 = Mathf.Lerp(c000, c100, u);
            float x10 = Mathf.Lerp(c010, c110, u);
            float x01 = Mathf.Lerp(c001, c101, u);
            float x11 = Mathf.Lerp(c011, c111, u);

            float y0 = Mathf.Lerp(x00, x10, v);
            float y1 = Mathf.Lerp(x01, x11, v);

            return Mathf.Lerp(y0, y1, w);
        }
    }
}
