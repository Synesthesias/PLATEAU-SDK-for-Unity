using LibTessDotNet.PLATEAU;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PLATEAU.RoadAdjust.RoadNetworkToMesh
{
    /// <summary>
    /// 輪郭線の図形から、<see cref="RnmContour.CutBy"/>の図形と重なる所を除きます。<see cref="RnmContour.CutBy"/>の図形が自分と重なるときだけ行います。
    /// 自分と重ならない道路でも、もとのデータで車道の細い部分が歩道に入り込んでいることがあり、そこを除くと歩道に切れ込みができるためです。
    /// 道路のマテリアルは半透明で深度を書かないため、重なった所ではあとに描く歩道が車道を隠します。
    /// 描く順を車道が後になるように替えると、低い角度から見たときに手前の縁石や歩道の端が車道に塗りつぶされるので、重なる所だけを除きます。
    /// </summary>
    internal static class RnmContourCutter
    {
        /// <summary> 重なりがこの面積(平方メートル)以下なら除きません。隣り合う歩道と車道は、境目の線の誤差でわずかに重なることがあります。 </summary>
        private const float MinOverlapArea = 1f;

        private static readonly Vec3 Up = new Vec3(0, 1, 0);

        /// <summary>
        /// 重なりがあれば、除いたあとの図形をテッセレートしたものと、その図形に合わせて段差の線を替えた輪郭線を返します。なければfalseを返します。
        /// </summary>
        public static bool TryCut(RnmContour contour, CombineCallback combine, out Tess tess, out RnmContour cutContour)
        {
            tess = null;
            cutContour = null;
            if (contour.CutBy.Count == 0 || contour.Count < 3) return false;

            if (!contour.CutBy.Any(c => OverlapsItself(c, combine))) return false;

            // 自分と交差した輪郭線は、場所によって回る向きが逆になります。向きをそろえるため、先にそれぞれの外形にします。
            var target = Outline(new[] { ToTessContour(contour) }, WindingRule.NonZero, combine);
            var cutters = contour.CutBy
                .Where(c => c.Count >= 3)
                .SelectMany(c => Outline(new[] { ToTessContour(c) }, WindingRule.NonZero, combine))
                .ToList();
            cutters = Outline(cutters, WindingRule.NonZero, combine);
            if (target.Count == 0 || cutters.Count == 0) return false;
            if (Area(Tessellate(target.Concat(cutters), WindingRule.AbsGeqTwo, ElementType.Polygons, combine)) <= MinOverlapArea) return false;

            foreach (var cutter in cutters) System.Array.Reverse(cutter);
            var rest = Outline(target.Concat(cutters), WindingRule.Positive, combine);
            tess = Tessellate(rest, WindingRule.NonZero, ElementType.Polygons, combine);

            cutContour = contour.CopyWithoutModifier();
            var edges = rest.Select(ring => ring.Select(v => new Vector3(v.Position.X, v.Position.Y, v.Position.Z)).ToArray()).ToList();
            foreach (var modifier in contour.TessModifiers)
            {
                cutContour.AddModifier(modifier is RnmTessModifierPileUp pileUp ? pileUp.WithEdges(edges) : modifier);
            }

            return true;
        }

        /// <summary> 図形が一周するなどして、自分と重なる所があるか。 </summary>
        private static bool OverlapsItself(RnmContour contour, CombineCallback combine) =>
            contour.Count >= 3 &&
            Area(Tessellate(new[] { ToTessContour(contour) }, WindingRule.AbsGeqTwo, ElementType.Polygons, combine)) > MinOverlapArea;

        private static ContourVertex[] ToTessContour(RnmContour contour) => contour
            .Select(v => new ContourVertex { Position = new Vec3(v.Position.x, v.Position.y, v.Position.z), Data = v.UV1 })
            .ToArray();

        /// <summary> 塗られる範囲の外形。どの線も、塗られる側が同じ側になる向きに回ります。 </summary>
        private static List<ContourVertex[]> Outline(IEnumerable<ContourVertex[]> contours, WindingRule rule, CombineCallback combine)
        {
            var tess = Tessellate(contours, rule, ElementType.BoundaryContours, combine);
            var result = new List<ContourVertex[]>();
            for (var i = 0; i < tess.ElementCount; i++)
            {
                result.Add(tess.Vertices.Skip(tess.Elements[i * 2]).Take(tess.Elements[i * 2 + 1]).ToArray());
            }

            return result;
        }

        private static Tess Tessellate(IEnumerable<ContourVertex[]> contours, WindingRule rule, ElementType type, CombineCallback combine)
        {
            var tess = new Tess();
            // 点の並びをそのまま使うため、向きを変えないようにします。
            foreach (var contour in contours) tess.AddContour(contour, ContourOrientation.Original);
            tess.Tessellate(rule, type, 3, combine, Up);
            return tess;
        }

        private static float Area(Tess tess)
        {
            var area = 0f;
            for (var i = 0; i < tess.ElementCount; i++)
            {
                var a = tess.Vertices[tess.Elements[i * 3]].Position;
                var b = tess.Vertices[tess.Elements[i * 3 + 1]].Position;
                var c = tess.Vertices[tess.Elements[i * 3 + 2]].Position;
                area += Mathf.Abs((b.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (b.Z - a.Z)) * 0.5f;
            }

            return area;
        }
    }
}
