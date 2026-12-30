using NUnit.Framework;
using PLATEAU.Editor.RoadNetwork.EditingSystemSubMod;
using PLATEAU.RoadAdjust.RoadNetworkToMesh;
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

        [TestCase(1f, TestName = "道路が 1 本だけの交差点は、道路の切り口が外へ折れていても時計回りのまま")]
        [TestCase(-1f, TestName = "道路が 1 本だけの交差点は、道路の切り口が内へ折れていても時計回りのまま")]
        public void 道路の切り口が折れていても時計回りのまま(float middleZ)
        {
            // 手前の道路の幅を変えると、切り口の 3 点が一直線に並ばなくなる
            var road = new RnRoad();
            var middle = new Vector3(5f, 0f, middleZ);
            var intersection = new RnIntersection();
            intersection.AddEdge(road, Way(new Vector3(10, 0, 0), middle));
            intersection.AddEdge(road, Way(middle, new Vector3(0, 0, 0)));
            intersection.AddEdge(null, Way(new Vector3(0, 0, 0), new Vector3(0, 0, 10), new Vector3(10, 0, 10), new Vector3(10, 0, 0)));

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

        [TestCase(true, TestName = "歩道のない道路の始点側の行き止まりに置く十字の交差点は、道路の正面に左右対称にできる")]
        [TestCase(false, TestName = "歩道のない道路の終点側の行き止まりに置く十字の交差点は、道路の正面に左右対称にできる")]
        public void 歩道のない行き止まりに置く十字の交差点は道路の正面にできる(bool isPrev)
        {
            // +z 向きの幅 8 m の道路。行き止まりの端は z = 0（始点側）と z = 40（終点側）
            const float width = 8f;
            var left = Enumerable.Range(0, 9).Select(i => new RnPoint(new Vector3(-width / 2, 0, i * 5f))).ToList();
            var right = Enumerable.Range(0, 9).Select(i => new RnPoint(new Vector3(width / 2, 0, i * 5f))).ToList();
            var road = new RnRoad();
            road.AddMainLane(new RnLane(
                new RnWay(new RnLineString(left)), new RnWay(new RnLineString(right)),
                new RnWay(new RnLineString(new[] { left.First(), right.First() })), new RnWay(new RnLineString(new[] { left.Last(), right.Last() }))));
            var center = isPrev ? Vector3.zero : new Vector3(0, 0, 40);
            var forward = isPrev ? Vector3.back : Vector3.forward;
            var edgeInfo = new RoadEdgeInfo { Edge = new ExtensibleRoadEdge(road.CreateRoadGroup(), isPrev, center, forward) };

            var data = RnIntersectionAdder.CreateIntersectionGeometryData(edgeInfo);
            var exterior = RnIntersectionAdder.CalcExteriorPoints(
                data.Forward, data.Right, data.FirstPoint, data.LastPoint, data.BorderLength,
                data.LeftSideWalkEdgeLength, data.RightSideWalkEdgeLength, data.LongerSideWalkEdgeLength,
                data.LeftSideWalkOuterPoint, data.RightSideWalkOuterPoint, TIntersectionType.None);

            // 十字は道路の両側へ 3 m ずつ張り出す
            var lateral = exterior.Select(p => Vector3.Dot(p.Vertex - center, data.Right)).ToList();
            Assert.That(lateral.Min(), Is.EqualTo(-(width / 2 + 3f)).Within(0.01f));
            Assert.That(lateral.Max(), Is.EqualTo(width / 2 + 3f).Within(0.01f));
        }

        [Test]
        public void 車線と別の線で持つ歩道の内側の線も延ばした先まで届く([Values] bool isPrev, [Values] bool isSideWalkReversed)
        {
            // +z 向きの幅 8 m の道路の両側に、幅 2 m の歩道がある。歩道の内側の線は、行き止まりの端の点だけを車線と共有する
            var left = Enumerable.Range(0, 9).Select(i => new RnPoint(new Vector3(-4, 0, i * 5f))).ToList();
            var right = Enumerable.Range(0, 9).Select(i => new RnPoint(new Vector3(4, 0, i * 5f))).ToList();
            var road = new RnRoad();
            road.AddMainLane(new RnLane(
                new RnWay(new RnLineString(left)), new RnWay(new RnLineString(right)),
                new RnWay(new RnLineString(new[] { left.First(), right.First() })), new RnWay(new RnLineString(new[] { left.Last(), right.Last() }))));
            var leftSideWalk = CreateSideWalkAtEnd(road, left, -6, isPrev, isSideWalkReversed);
            var rightSideWalk = CreateSideWalkAtEnd(road, right, 6, isPrev, isSideWalkReversed);
            var center = isPrev ? Vector3.zero : new Vector3(0, 0, 40);
            var forward = isPrev ? Vector3.back : Vector3.forward;
            var spline = new Spline { center, center + forward * 15f, center + forward * 30f };

            RnRoadAdder.ExtendRoad(new ExtensibleRoadEdge(road.CreateRoadGroup(), isPrev, center, forward), spline);

            foreach (var (sideWalk, x) in new[] { (leftSideWalk, -1f), (rightSideWalk, 1f) })
            {
                var inside = sideWalk.InsideWay.Vertices.OrderBy(v => Vector3.Dot(v - center, forward)).ToList();
                var outside = sideWalk.OutsideWay.Vertices.OrderBy(v => Vector3.Dot(v - center, forward)).ToList();
                Assert.That(Vector3.Distance(inside.Last(), center + forward * 30f + Vector3.right * (4f * x)), Is.LessThan(0.01f));
                Assert.That(Vector3.Distance(outside.Last(), center + forward * 30f + Vector3.right * (6f * x)), Is.LessThan(0.01f));
                Assert.That(inside.Zip(inside.Skip(1), Vector3.Distance).Min(), Is.GreaterThan(0.01f), "同じ点が続いている");
            }
        }

        [Test]
        public void 行き止まりを回り込む歩道は延ばさない([Values] bool endsAtEdge, [Values] bool sharesRightEnd)
        {
            // 歩道の内側の線が、行き止まりの左端の点か、さらに手前の左側から、端に沿って右側まで続く。
            // 都市モデルから作った道路では、右端の点が、車線の点とわずかにずれた別の点になっていることがある
            var left = new List<RnPoint> { new(new Vector3(-4, 0, 0)), new(new Vector3(-4, 0, 40)) };
            var right = new List<RnPoint> { new(new Vector3(4, 0, 0)), new(new Vector3(4, 0, 40)) };
            var road = new RnRoad();
            road.AddMainLane(new RnLane(
                new RnWay(new RnLineString(left)), new RnWay(new RnLineString(right)),
                new RnWay(new RnLineString(new[] { left[0], right[0] })), new RnWay(new RnLineString(new[] { left[1], right[1] }))));
            var inside = new[] { new RnPoint(new Vector3(-4, 0, 20)), left[1], sharesRightEnd ? right[1] : new RnPoint(new Vector3(4.01f, 0, 40.01f)), new RnPoint(new Vector3(4, 0, 20)) };
            var sideWalk = RnSideWalk.Create(road,
                Way(new Vector3(-6, 0, 20), new Vector3(-6, 0, 42), new Vector3(6, 0, 42), new Vector3(6, 0, 20)),
                new RnWay(new RnLineString(inside.Skip(endsAtEdge ? 1 : 0))), null, null);
            var before = sideWalk.InsideWay.Vertices.Concat(sideWalk.OutsideWay.Vertices).ToList();
            var center = new Vector3(0, 0, 40);

            RnRoadAdder.ExtendRoad(new ExtensibleRoadEdge(road.CreateRoadGroup(), false, center, Vector3.forward),
                new Spline { center, center + Vector3.forward * 30f });

            CollectionAssert.AreEqual(before, sideWalk.InsideWay.Vertices.Concat(sideWalk.OutsideWay.Vertices).ToList());
            Assert.That(road.MainLanes[0].LeftWay.Vertices.Max(v => v.z), Is.EqualTo(70f).Within(0.01f));
        }

        [Test]
        public void 行き止まりの手前で曲がる道路も端の幅のまま延ばす()
        {
            // 斜めに進んできた幅 8 m の道路が、行き止まりの端でだけ +z を向く
            var road = CreateRoad(new[] { new Vector3(-24, 0, 20), new Vector3(-4, 0, 40) }, new[] { new Vector3(-16, 0, 20), new Vector3(4, 0, 40) });
            var center = new Vector3(0, 0, 40);

            RnRoadAdder.ExtendRoad(new ExtensibleRoadEdge(road.CreateRoadGroup(), false, center, Vector3.forward), new Spline { center, center + Vector3.forward * 30f });

            Assert.That(Vector3.Distance(road.MainLanes[0].LeftWay.Vertices.Last(), new Vector3(-4, 0, 70)), Is.LessThan(0.01f));
            Assert.That(Vector3.Distance(road.MainLanes[0].RightWay.Vertices.Last(), new Vector3(4, 0, 70)), Is.LessThan(0.01f));
        }

        [TestCase(false, TestName = "斜めに切れた行き止まりは、線が端を横切る位置から延ばす")]
        [TestCase(true, TestName = "端より先に点がいくつもある行き止まりも、線が端を横切る位置から延ばす")]
        public void 端より先に出た線は端を横切る位置から延ばす(bool hasPointBeyondEdge)
        {
            // 1 m 進むごとに右へ 0.25 m ずれる道路。左の線だけが、端の中心（z = 40）より 2 m 先まで出ている
            var left = new List<Vector3> { new(-14, 0, 0), new(-6, 0, 32), new(-3.5f, 0, 42) };
            if (hasPointBeyondEdge)
                left.Insert(2, new Vector3(-3.75f, 0, 41));
            var road = CreateRoad(left.ToArray(), new[] { new Vector3(-6, 0, 0), new Vector3(3.5f, 0, 38) });
            var center = new Vector3(0, 0, 40);

            RnRoadAdder.ExtendRoad(new ExtensibleRoadEdge(road.CreateRoadGroup(), false, center, Vector3.forward), new Spline { center, center + Vector3.forward * 30f });

            Assert.That(Vector3.Distance(road.MainLanes[0].LeftWay.Vertices.Last(), new Vector3(-4, 0, 70)), Is.LessThan(0.01f));
            Assert.That(road.MainLanes[0].LeftWay.Vertices.Where(v => v.z > 40.1f).Select(v => v.x), Is.All.EqualTo(-4f).Within(0.01f));
        }

        [Test]
        public void 外側の線が行き止まりの端から横へ長く続く歩道は決まった幅で延ばす()
        {
            // 右の歩道の外側の線が、車道の端の点から横へ 26 m 続く
            var road = CreateRoad(new[] { new Vector3(-4, 0, 0), new Vector3(-4, 0, 40) }, new[] { new Vector3(4, 0, 0), new Vector3(4, 0, 40) });
            var right = road.MainLanes[0].RightWay.LineString.Points;
            var sideWalk = RnSideWalk.Create(road,
                new RnWay(new RnLineString(new[] { new RnPoint(new Vector3(30, 0, 20)), new RnPoint(new Vector3(30, 0, 40)), right.Last() })),
                new RnWay(new RnLineString(new[] { new RnPoint(new Vector3(4, 0, 20)), right.Last() })), null, null);
            var center = new Vector3(0, 0, 40);

            RnRoadAdder.ExtendRoad(new ExtensibleRoadEdge(road.CreateRoadGroup(), false, center, Vector3.forward), new Spline { center, center + Vector3.forward * 30f });

            Assert.That(sideWalk.OutsideWay.Vertices.Where(v => v.z > 41f).Select(v => v.x), Is.All.EqualTo(7f).Within(0.01f));
        }

        [Test]
        public void 外側の線が車道と違う高さで端を回り込む歩道も同じ幅で延ばす()
        {
            // 右の歩道（3 m）の外側の線が、車道より 2 m 高い所から、端の辺に沿って車道の端の点まで下りる
            var road = CreateRoad(new[] { new Vector3(-4, 0, 0), new Vector3(-4, 0, 40) }, new[] { new Vector3(4, 0, 0), new Vector3(4, 0, 40) });
            var right = road.MainLanes[0].RightWay.LineString.Points;
            var sideWalk = RnSideWalk.Create(road,
                new RnWay(new RnLineString(new[] { new RnPoint(new Vector3(7, 2, 20)), new RnPoint(new Vector3(7, 2, 40)), right.Last() })),
                new RnWay(new RnLineString(new[] { new RnPoint(new Vector3(4, 0, 20)), right.Last() })), null, null);
            var center = new Vector3(0, 0, 40);

            RnRoadAdder.ExtendRoad(new ExtensibleRoadEdge(road.CreateRoadGroup(), false, center, Vector3.forward), new Spline { center, center + Vector3.forward * 30f });

            Assert.That(sideWalk.OutsideWay.Vertices.Where(v => v.z > 41f).Select(v => v.x), Is.All.EqualTo(7f).Within(0.01f));
        }

        [Test]
        public void 片方の端だけが隣の歩道に接する曲がった道路はカーブの内側を塗らない()
        {
            // 右へ直角に曲がる道路の始点側だけに、歩道のある道路がつながる
            var road = CreateRoad(new[] { new Vector3(-4, 0, 0), new Vector3(-4, 0, 44), new Vector3(40, 0, 44) }, new[] { new Vector3(4, 0, 0), new Vector3(4, 0, 36), new Vector3(40, 0, 36) });
            var neighbor = CreateRoad(new[] { new Vector3(-4, 0, -40), new Vector3(-4, 0, 0) }, new[] { new Vector3(4, 0, -40), new Vector3(4, 0, 0) });
            RnSideWalk.Create(neighbor, Way(new Vector3(6, 0, -40), new Vector3(6, 0, 0)), Way(new Vector3(4, 0, -40), new Vector3(4, 0, 0)),
                Way(new Vector3(4, 0, -40), new Vector3(6, 0, -40)), Way(new Vector3(4, 0, 0), new Vector3(6, 0, 0)));
            road.SetPrevNext(neighbor, null);

            var contours = new RnmContourGeneratorCarLane().GenerateCarLane(road).ToList();

            Assert.That(contours, Has.Count.EqualTo(1), "車線の路面のほかに塗りがある");
        }

        [Test]
        public void 片方の端だけが隣の歩道に接する短い道路は歩道がない所を車道として塗る()
        {
            var road = CreateRoad(new[] { new Vector3(-4, 0, 0), new Vector3(-4, 0, 10) }, new[] { new Vector3(4, 0, 0), new Vector3(4, 0, 10) });
            var neighbor = CreateRoad(new[] { new Vector3(-4, 0, -40), new Vector3(-4, 0, 0) }, new[] { new Vector3(4, 0, -40), new Vector3(4, 0, 0) });
            RnSideWalk.Create(neighbor, Way(new Vector3(6, 0, -40), new Vector3(6, 0, 0)), Way(new Vector3(4, 0, -40), new Vector3(4, 0, 0)),
                Way(new Vector3(4, 0, -40), new Vector3(6, 0, -40)), Way(new Vector3(4, 0, 0), new Vector3(6, 0, 0)));
            road.SetPrevNext(neighbor, null);

            var contours = new RnmContourGeneratorCarLane().GenerateCarLane(road).ToList();

            Assert.That(contours, Has.Count.EqualTo(2), "隣の歩道の端との間が塗られていない");
        }

        [TestCase(30f, 1, TestName = "両端が隣の歩道に接していても、大きく回り込む道路は内側を塗らない")]
        [TestCase(0f, 2, TestName = "両端が隣の歩道に接するまっすぐな道路は、歩道がない所を車道として塗る")]
        public void 両端が隣の歩道に接する道路(float bulge, int expectedContours)
        {
            var road = CreateRoad(new[] { new Vector3(-4, 0, 0), new Vector3(-4 - bulge, 0, 20), new Vector3(-4, 0, 40) }, new[] { new Vector3(4, 0, 0), new Vector3(4 - bulge, 0, 20), new Vector3(4, 0, 40) });
            RnRoad Neighbor(float from, float to)
            {
                var neighbor = CreateRoad(new[] { new Vector3(-4, 0, from), new Vector3(-4, 0, to) }, new[] { new Vector3(4, 0, from), new Vector3(4, 0, to) });
                RnSideWalk.Create(neighbor, Way(new Vector3(6, 0, from), new Vector3(6, 0, to)), Way(new Vector3(4, 0, from), new Vector3(4, 0, to)),
                    Way(new Vector3(4, 0, from), new Vector3(6, 0, from)), Way(new Vector3(4, 0, to), new Vector3(6, 0, to)));
                return neighbor;
            }
            road.SetPrevNext(Neighbor(-40, 0), Neighbor(40, 80));

            var contours = new RnmContourGeneratorCarLane().GenerateCarLane(road).ToList();

            Assert.That(contours, Has.Count.EqualTo(expectedContours));
        }

        [Test]
        public void 一周して自分と交差する道路の歩道は車道と重なる所を除く()
        {
            // 東へ進み、左回りに一周して、始めの直線をまたいで南へ抜ける道路。歩道は外側（右）にある
            var center = new[] { new Vector3(0, 0, 0), new Vector3(80, 0, 0), new Vector3(80, 0, 40), new Vector3(40, 0, 40), new Vector3(40, 0, -40) };
            Vector3[] Right(float d) => new[] { new Vector3(0, 0, -d), new Vector3(80 + d, 0, -d), new Vector3(80 + d, 0, 40 + d), new Vector3(40 - d, 0, 40 + d), new Vector3(40 - d, 0, -40) };
            Assert.That(Right(0), Is.EqualTo(center));
            var road = CreateRoad(Right(-4), Right(4));
            AddSideWalk(road, Right(4), Right(10));

            var mesh = GenerateMesh(road, out var materials);

            var walk = materials.Single(m => m.Value == RnmMaterialType.SideWalk).Key;
            Assert.That(Covers(mesh, walk, new Vector2(40, 0)), Is.False, "車道が交わる所");
            Assert.That(Covers(mesh, walk, new Vector2(32, 0)), Is.False, "始めの直線の車道に、南へ抜ける側の歩道が重なる所");
            Assert.That(Covers(mesh, walk, new Vector2(20, -7)), Is.True, "重ならない所の歩道");
            Assert.That(Covers(mesh, walk, new Vector2(87, 20)), Is.True, "重ならない所の歩道");
        }

        [TestCase(1, 1)]
        [TestCase(2, 1)]
        public void 一周して自分と交差する道路の車線を増やしても輪の内側は塗らない(int leftCount, int rightCount)
        {
            // 東へ進み、左回りに一周して、始めの直線をまたいで南へ抜ける道路。
            Vector3[] Right(float d) => new[] { new Vector3(0, 0, -d), new Vector3(80 + d, 0, -d), new Vector3(80 + d, 0, 40 + d), new Vector3(20 - d, 0, 40 + d), new Vector3(20 - d, 0, -40) };
            var road = CreateRoad(Right(-4), Right(4));

            road.CreateRoadGroup().SetLaneCount(leftCount, rightCount);

            Assert.That(road.MainLanes, Has.Count.EqualTo(leftCount + rightCount));
            var mesh = GenerateMesh(road, out var materials);
            var carLane = materials.Single(m => m.Value == RnmMaterialType.RoadCarLane).Key;
            Assert.That(Covers(mesh, carLane, new Vector2(50, 20)), Is.False, "輪の内側");
            // 車線の境目の線の上を避けて、左右の車線の中を見る
            foreach (var d in new[] { -3f, 3f })
            {
                Assert.That(Covers(mesh, carLane, new Vector2(50, -d)), Is.True, "始めの直線");
                Assert.That(Covers(mesh, carLane, new Vector2(80 + d, 20)), Is.True, "一周の途中");
                Assert.That(Covers(mesh, carLane, new Vector2(20 - d, -20)), Is.True, "一周のあと");
            }
        }

        [Test]
        public void 自分と重ならない道路の歩道は形を変えない()
        {
            var road = CreateRoad(new[] { new Vector3(-4, 0, 0), new Vector3(-4, 0, 44), new Vector3(40, 0, 44) }, new[] { new Vector3(4, 0, 0), new Vector3(4, 0, 36), new Vector3(40, 0, 36) });
            AddSideWalk(road, new[] { new Vector3(4, 0, 0), new Vector3(4, 0, 36), new Vector3(40, 0, 36) }, new[] { new Vector3(7, 0, 0), new Vector3(7, 0, 33), new Vector3(40, 0, 33) });

            var cut = GenerateMesh(road, out _);
            var original = GenerateMesh(road, out _, cutsSideWalks: false);

            Assert.That(cut.vertices, Is.EqualTo(original.vertices));
            Assert.That(cut.triangles, Is.EqualTo(original.triangles));
        }

        [Test]
        public void 一周していない道路の歩道は車道が入り込んでいても形を変えない()
        {
            // 車道の右端が、途中で歩道の中へ細く入り込む
            var road = CreateRoad(new[] { new Vector3(-4, 0, 0), new Vector3(-4, 0, 60) },
                new[] { new Vector3(4, 0, 0), new Vector3(4, 0, 20), new Vector3(8, 0, 21), new Vector3(8, 0, 23), new Vector3(4, 0, 24), new Vector3(4, 0, 60) });
            AddSideWalk(road, new[] { new Vector3(4, 0, 0), new Vector3(4, 0, 60) }, new[] { new Vector3(10, 0, 0), new Vector3(10, 0, 60) });

            Assert.That(GenerateMesh(road, out _).vertices, Is.EqualTo(GenerateMesh(road, out _, cutsSideWalks: false).vertices));
        }

        private static void AddSideWalk(RnRoad road, Vector3[] inside, Vector3[] outside) =>
            RnSideWalk.Create(road, Way(outside), Way(inside), Way(inside.First(), outside.First()), Way(inside.Last(), outside.Last()));

        private static Mesh GenerateMesh(RnRoad road, out Dictionary<int, RnmMaterialType> materials, bool cutsSideWalks = true)
        {
            var carLanes = new RnmContourGeneratorCarLane().GenerateCarLane(road).ToArray();
            var sideWalks = new RnmContourGeneratorSidewalk().GenerateSidewalks(road).ToArray();
            if (cutsSideWalks)
            {
                foreach (var sideWalk in sideWalks) sideWalk.CutBy = carLanes;
            }

            return new ContourToMesh().Generate(new RnmContourMesh(Array.Empty<RoadReproduceSource>(), carLanes.Concat(sideWalks)), out materials);
        }

        private static bool Covers(Mesh mesh, int subMesh, Vector2 position)
        {
            var vertices = mesh.vertices;
            var triangles = mesh.GetTriangles(subMesh);
            float Side(Vector3 a, Vector3 b) => (b.x - a.x) * (position.y - a.z) - (b.z - a.z) * (position.x - a.x);
            return Enumerable.Range(0, triangles.Length / 3).Any(i =>
            {
                var (a, b, c) = (vertices[triangles[i * 3]], vertices[triangles[i * 3 + 1]], vertices[triangles[i * 3 + 2]]);
                var sides = new[] { Side(a, b), Side(b, c), Side(c, a) };
                return sides.All(s => s > 0f) || sides.All(s => s < 0f);
            });
        }

        [TestCase(0f, TestName = "幅 0 の歩道がある道路を途中で切っても、歩道の外側の線と車道の端の線は点を共有しない")]
        [TestCase(2f, TestName = "幅のある歩道がある道路を途中で切っても、歩道の外側の線と車道の端の線は点を共有しない")]
        public void 道路を切っても歩道の外側の線と車道の端は点を共有しない(float sideWalkWidth)
        {
            var road = CreateRoad(new[] { new Vector3(-4, 0, 0), new Vector3(-4, 0, 40) }, new[] { new Vector3(4, 0, 0), new Vector3(4, 0, 40) });
            var model = new RnModel();
            model.AddRoad(road);
            foreach (var (inside, x) in new[] { (road.MainLanes[0].LeftWay, -4f - sideWalkWidth), (road.MainLanes[0].RightWay, 4f + sideWalkWidth) })
            {
                var outside = Way(new Vector3(x, 0, 0), new Vector3(x, 0, 40));
                model.AddSideWalk(RnSideWalk.Create(road, outside, new RnWay(inside.LineString),
                    new RnWay(new RnLineString(new[] { inside.GetPoint(0), outside.GetPoint(0) })), new RnWay(new RnLineString(new[] { inside.GetPoint(1), outside.GetPoint(1) }))));
            }

            var result = model.SliceRoadHorizontal(road, new LineSegment3D(new Vector3(-20, 0, 35), new Vector3(20, 0, 35)));

            Assert.That(result.Result, Is.EqualTo(RnModelEx.RoadCutResult.Success));
            foreach (var sliced in new[] { result.PrevRoad, result.NextRoad })
            {
                var carriage = sliced.MainLanes.SelectMany(l => l.BothWays).SelectMany(w => w.Points).ToHashSet();
                Assert.That(sliced.SideWalks, Has.Count.EqualTo(2));
                foreach (var sideWalk in sliced.SideWalks)
                {
                    Assert.That(sideWalk.OutsideWay.Points.Any(carriage.Contains), Is.False, "歩道を広げると車道の端も動く");
                    Assert.That(sideWalk.InsideWay.Points.All(carriage.Contains), Is.True, "車道の端を動かしても歩道がついてこない");
                }
            }
        }

        [TestCase(false, false, TestName = "交差点の左の歩道の端の線が外側から始まっていても、足した道路の外側に歩道が付く")]
        [TestCase(false, true, TestName = "交差点の左の歩道の端の線が車道側から始まっていても、足した道路の外側に歩道が付く")]
        [TestCase(true, false, TestName = "交差点の右の歩道の端の線が外側から始まっていても、足した道路の外側に歩道が付く")]
        [TestCase(true, true, TestName = "交差点の右の歩道の端の線が車道側から始まっていても、足した道路の外側に歩道が付く")]
        public void 交差点から足した道路の歩道は車道の外側に付く(bool isRight, bool startsAtCarriage)
        {
            var road = AddRoadToIntersectionWithSideWalk(isRight, 3f, startsAtCarriage);

            var sideWalk = road.SideWalks.Single();
            var side = isRight ? 1f : -1f;
            Assert.That(sideWalk.InsideWay.Vertices.Select(v => v.x * side), Is.All.EqualTo(5f).Within(0.01f));
            Assert.That(sideWalk.OutsideWay.Vertices.Select(v => v.x * side), Is.All.EqualTo(8f).Within(0.01f));
        }

        [Test]
        public void 交差点の歩道の端の線が空いた辺に重なるときは足した道路に歩道を付けない([Values] bool isRight, [Values] bool startsAtCarriage)
        {
            var road = AddRoadToIntersectionWithSideWalk(isRight, -3f, startsAtCarriage);

            Assert.That(road.SideWalks, Is.Empty, "歩道が車道を覆う");
            Assert.That(road.MainLanes.Single().LeftWay.Vertices.Select(v => v.x), Is.All.EqualTo(-5f).Within(0.01f));
            Assert.That(road.MainLanes.Single().RightWay.Vertices.Select(v => v.x), Is.All.EqualTo(5f).Within(0.01f));
        }

        /// <summary>
        /// 一辺 10 m の交差点の、+z 側の空いた辺から道路を足す。
        /// 交差点の片側には歩道があり、その端の線は、空いた辺の端から外側へ edgeLength だけ続く（負なら空いた辺の上へ続く）。
        /// </summary>
        private static RnRoad AddRoadToIntersectionWithSideWalk(bool isRight, float edgeLength, bool startsAtCarriage)
        {
            var frontLeft = new RnPoint(new Vector3(-5, 0, 0));
            var frontRight = new RnPoint(new Vector3(5, 0, 0));
            var backLeft = new RnPoint(new Vector3(-5, 0, -10));
            var backRight = new RnPoint(new Vector3(5, 0, -10));
            var intersection = new RnIntersection();
            intersection.AddEdge(null, new RnWay(new RnLineString(new[] { backLeft, frontLeft })));
            intersection.AddEdge(null, new RnWay(new RnLineString(new[] { frontLeft, frontRight })));
            intersection.AddEdge(null, new RnWay(new RnLineString(new[] { frontRight, backRight })));
            intersection.AddEdge(null, new RnWay(new RnLineString(new[] { backRight, backLeft })));
            var model = new RnModel();
            model.AddIntersection(intersection);

            var side = isRight ? 1f : -1f;
            var outerFront = new RnPoint(new Vector3((5f + edgeLength) * side, 0, 0));
            var outerBack = new RnPoint(new Vector3(8f * side, 0, -10));
            var edge = new[] { outerFront, isRight ? frontRight : frontLeft };
            var sideWalk = RnSideWalk.Create(intersection,
                new RnWay(new RnLineString(new[] { outerFront, outerBack })),
                new RnWay(new RnLineString(new[] { isRight ? frontRight : frontLeft, isRight ? backRight : backLeft })),
                new RnWay(new RnLineString(startsAtCarriage ? edge.Reverse() : edge)), null);
            intersection.AddSideWalk(sideWalk);
            model.AddSideWalk(sideWalk);

            var front = intersection.Edges.Single(e => e.Border.Vertices.All(v => v.z == 0f));
            RnRoadAdder.AddRoadAlongSpline(model, new ExtensibleIntersectionEdge(intersection, front, 0, Vector3.zero, Vector3.forward),
                new Spline { Vector3.zero, Vector3.forward * 20f, Vector3.forward * 40f }, out var road);
            return road;
        }

        private static RnRoad CreateRoad(Vector3[] left, Vector3[] right)
        {
            var leftPoints = left.Select(v => new RnPoint(v)).ToList();
            var rightPoints = right.Select(v => new RnPoint(v)).ToList();
            var road = new RnRoad();
            road.AddMainLane(new RnLane(
                new RnWay(new RnLineString(leftPoints)), new RnWay(new RnLineString(rightPoints)),
                new RnWay(new RnLineString(new[] { leftPoints.First(), rightPoints.First() })), new RnWay(new RnLineString(new[] { leftPoints.Last(), rightPoints.Last() }))));
            return road;
        }

        /// <summary> 車線の線の、行き止まりの端から 10 m の間に沿う歩道。 </summary>
        private static RnSideWalk CreateSideWalkAtEnd(RnRoad road, List<RnPoint> lanePoints, float outsideX, bool isPrev, bool isReversed)
        {
            var inside = isPrev ? lanePoints.Take(3).ToList() : lanePoints.Skip(6).ToList();
            var outside = inside.Select(p => new RnPoint(new Vector3(outsideX, 0, p.Vertex.z))).ToList();
            if (isReversed)
            {
                inside.Reverse();
                outside.Reverse();
            }

            return RnSideWalk.Create(road, new RnWay(new RnLineString(outside)), new RnWay(new RnLineString(inside)),
                new RnWay(new RnLineString(new[] { inside.First(), outside.First() })), new RnWay(new RnLineString(new[] { inside.Last(), outside.Last() })));
        }
    }
}
