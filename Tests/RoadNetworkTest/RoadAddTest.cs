using NUnit.Framework;
using PLATEAU.RoadNetwork.AddSystem;
using PLATEAU.RoadNetwork.Structure;
using PLATEAU.Util.GeoGraph;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Splines;

namespace Tests.RoadNetworkTest
{
    public class RoadAddTest
    {
        [Test]
        public void 終端に足したノットは足した順に並ぶ()
        {
            // さいたまのデータで、浮動小数の誤差により終端の手前に入った点の並び
            var start = new Vector3(481.6f, 11.11f, 224.8f);
            var points = new[]
            {
                new Vector3(481.7f, 10.67f, 228.8f), new Vector3(481.8f, 10.41f, 232.8f), new Vector3(482.0f, 10.24f, 236.9f),
                new Vector3(482.1f, 10.13f, 240.9f), new Vector3(482.3f, 10.01f, 244.9f), new Vector3(483.2f, 9.84f, 249.0f),
                new Vector3(484.1f, 9.99f, 253.0f), new Vector3(485.1f, 9.63f, 257.1f), new Vector3(486.0f, 9.54f, 261.2f),
                new Vector3(486.9f, 9.44f, 265.3f),
            };
            var spline = new Spline();
            var core = new SplineEditorCore(spline);
            core.AddStartKnot(start, Vector3.forward);

            foreach (var point in points)
            {
                core.AddKnotAtT(point, 1f);
            }

            var knots = Enumerable.Range(0, spline.Count).Select(i => (Vector3)spline[i].Position).ToList();
            CollectionAssert.AreEqual(new[] { start }.Concat(points), knots);
        }

        [Test]
        public void ノットのあるスプラインには始点ノットを置けない()
        {
            var spline = new Spline();
            var core = new SplineEditorCore(spline);
            core.AddStartKnot(Vector3.zero, Vector3.forward);

            Assert.Throws<InvalidOperationException>(() => core.AddStartKnot(new Vector3(0, 0, -5), Vector3.forward));
            Assert.That(spline.Count, Is.EqualTo(1));
            Assert.That((Vector3)spline[0].Position, Is.EqualTo(Vector3.zero));
        }

        /// <summary> 時計回りの四角形 (0,0)→(0,10)→(10,10)→(10,0) を、道路の切り口 (10,0)→(0,0) を split 本の辺に分けて交差点にする。 </summary>
        private static RnIntersection CreateClockwiseDeadEndIntersection(int split)
        {
            var intersection = new RnIntersection();
            for (var i = 0; i < split; i++)
            {
                var from = new Vector3(10f - 10f * i / split, 0f, 0f);
                var to = new Vector3(10f - 10f * (i + 1) / split, 0f, 0f);
                intersection.AddEdge(null, Way(from, to));
            }

            intersection.AddEdge(null, Way(new Vector3(0, 0, 0), new Vector3(0, 0, 10), new Vector3(10, 0, 10), new Vector3(10, 0, 0)));
            return intersection;
        }

        private static RnWay Way(params Vector3[] vertices) =>
            new RnWay(new RnLineString(vertices.Select(v => new RnPoint(v))));

        private static bool IsClockwise(RnIntersection intersection) =>
            GeoGraph2D.IsClockwise(intersection.Edges.SelectMany(e => e.Border.Vertices).Select(v => new Vector2(v.x, v.z)));

        [TestCase(1, TestName = "道路の切り口が 1 本の辺のとき、時計回りのまま")]
        [TestCase(2, TestName = "道路の切り口が 2 本の辺に分かれるとき、時計回りのまま")]
        public void 行き止まりに置いた交差点を整列しても時計回りのまま(int split)
        {
            var intersection = CreateClockwiseDeadEndIntersection(split);
            Assert.That(IsClockwise(intersection), Is.True);

            intersection.Align();

            Assert.That(IsClockwise(intersection), Is.True);
        }

        [TestCase(-0.004f, TestName = "始点がほぼ一直線で、最初の始点から同じ距離に始点が 2 つあっても、整列を繰り返して向きが入れ替わらない")]
        [TestCase(-0.003f, TestName = "始点がほぼ一直線のとき、整列を繰り返して向きが入れ替わらない")]
        public void 整列を繰り返しても向きが入れ替わらない(float lastStartZ)
        {
            // 始点は (0,0)・(10,0.004)・(5,0.009)・(10,lastStartZ) で、どれも x 軸から 1 cm 未満。最後の辺が大きい輪を描く
            var intersection = new RnIntersection();
            intersection.AddEdge(null, Way(new Vector3(0, 0, 0), new Vector3(10, 0, 0.004f)));
            intersection.AddEdge(null, Way(new Vector3(10, 0, 0.004f), new Vector3(5, 0, 0.009f)));
            intersection.AddEdge(null, Way(new Vector3(5, 0, 0.009f), new Vector3(10, 0, lastStartZ)));
            intersection.AddEdge(null, Way(new Vector3(10, 0, lastStartZ), new Vector3(-10, 0, -20), new Vector3(30, 0, -20), new Vector3(0, 0, 0)));

            intersection.Align();
            var once = intersection.Edges.Select(e => e.Border[0]).ToList();
            intersection.Align();

            CollectionAssert.AreEqual(once, intersection.Edges.Select(e => e.Border[0]).ToList());
        }

        [TestCase(1f, TestName = "輪郭が自己交差していても各辺の始点で決まる向きを変えない")]
        [TestCase(1f / 128f, TestName = "面積の小さい自己交差した輪郭でも各辺の始点で決まる向きを変えない")]
        public void 輪郭が自己交差していても各辺の始点で決まる向きを変えない(float scale)
        {
            // 各辺の始点は時計回りの四角形。最後の辺が四角形より大きい輪を逆向きに描いて自己交差するので、輪郭のすべての点では反時計回りになる
            Vector3 P(float x, float z) => new Vector3(x * scale, 0f, z * scale);

            var intersection = new RnIntersection();
            intersection.AddEdge(null, Way(P(0, 0), P(0, 10)));
            intersection.AddEdge(null, Way(P(0, 10), P(10, 10)));
            intersection.AddEdge(null, Way(P(10, 10), P(10, 0)));
            intersection.AddEdge(null, Way(P(10, 0), P(-10, -20), P(30, -20), P(0, 0)));
            Assert.That(IsClockwise(intersection), Is.False);

            intersection.Align();

            var starts = intersection.Edges.Select(e => new Vector2(e.Border[0].x, e.Border[0].z));
            Assert.That(GeoGraph2D.IsClockwise(starts), Is.True);
        }

        [TestCase(0, TestName = "辺の最初の区間に道路をつなぐと、その区間だけが道路の境界になる")]
        [TestCase(1, TestName = "辺の 2 番目の区間に道路をつなぐと、その区間だけが道路の境界になる")]
        [TestCase(2, TestName = "辺の後半の区間に道路をつなぐと、その区間だけが道路の境界になる")]
        [TestCase(3, TestName = "辺の最後の区間に道路をつなぐと、その区間だけが道路の境界になる")]
        public void 道路をつなぐ区間だけを辺から切り出す(int index)
        {
            var points = new[] { new Vector3(0, 0, 0), new Vector3(0, 0, 10), new Vector3(10, 0, 10), new Vector3(10, 0, 0), new Vector3(5, 0, 0) };
            var intersection = new RnIntersection();
            intersection.AddEdge(null, Way(points));
            intersection.AddEdge(null, Way(new Vector3(5, 0, 0), new Vector3(0, 0, 0)));
            var edge = intersection.Edges[0];

            new RnIntersectionEdgeMaker(intersection).Execute(edge, index);

            CollectionAssert.AreEqual(new[] { points[index], points[index + 1] }, edge.Border.Vertices.ToList());
            CollectionAssert.IsSubsetOf(points, intersection.Edges.SelectMany(e => e.Border.Vertices).ToList());
        }
    }
}
