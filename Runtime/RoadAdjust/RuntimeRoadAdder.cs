using PLATEAU.Editor.RoadNetwork.EditingSystemSubMod;
using PLATEAU.RoadNetwork;
using PLATEAU.RoadNetwork.AddSystem;
using PLATEAU.RoadNetwork.Structure;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Splines;

namespace PLATEAU.RoadAdjust
{
    /// <summary> 道路を足せる起点の種類です。 </summary>
    public enum RoadAddAnchorKind
    {
        /// <summary> 道路の行き止まりの端です。 </summary>
        DeadEnd,
        /// <summary> 交差点の、道路がつながっていない辺です。 </summary>
        IntersectionEdge,
    }

    /// <summary>
    /// 道路を足せる起点です。<see cref="RuntimeRoadAdder"/> が作ります。
    /// 道路を足したあとは、それより前に取得した起点は使えません。
    /// </summary>
    public readonly struct RoadAddAnchor
    {
        public RoadAddAnchorKind Kind { get; }

        /// <summary> 起点の中心です。行き止まりは中心線の端、交差点の辺はその線分の中点です。 </summary>
        public Vector3 Center { get; }

        /// <summary> 延ばす向きの単位ベクトルです。 </summary>
        public Vector3 Forward { get; }

        /// <summary> 起点の幅です。行き止まりは車道の幅、交差点の辺は線分の長さです。 </summary>
        public float Width { get; }

        internal RuntimeRoadAdder Owner { get; }
        internal int Generation { get; }
        internal ExtensibleRoadEdge DeadEnd { get; }
        internal ExtensibleIntersectionEdge IntersectionEdge { get; }

        internal RoadAddAnchor(RuntimeRoadAdder owner, int generation, ExtensibleRoadEdge deadEnd)
        {
            var road = deadEnd.road.Roads[0];
            Kind = RoadAddAnchorKind.DeadEnd;
            Center = deadEnd.center;
            Forward = deadEnd.forward.normalized;
            Width = road.GetMergedBorder(deadEnd.isPrev ? RnLaneBorderType.Prev : RnLaneBorderType.Next).CalcLength();
            Owner = owner;
            Generation = generation;
            DeadEnd = deadEnd;
            IntersectionEdge = default;
        }

        internal RoadAddAnchor(RuntimeRoadAdder owner, int generation, ExtensibleIntersectionEdge intersectionEdge)
        {
            var points = intersectionEdge.neighbor.Border.Points;
            Kind = RoadAddAnchorKind.IntersectionEdge;
            Center = intersectionEdge.center;
            Forward = intersectionEdge.forward.normalized;
            Width = Vector3.Distance(points.ElementAt(intersectionEdge.index).Vertex, points.ElementAt(intersectionEdge.index + 1).Vertex);
            Owner = owner;
            Generation = generation;
            DeadEnd = default;
            IntersectionEdge = intersectionEdge;
        }
    }

    /// <summary> <see cref="RuntimeRoadAdder"/> で道路を足した結果です。 </summary>
    public sealed class RoadAddResult
    {
        /// <summary> メッシュを作り直す道路と交差点です。足したものと、形や矢印の変わる既存のものを含みます。 </summary>
        public IReadOnlyList<RnRoadBase> Changed { get; }

        /// <summary>
        /// ネットワークから外れた道路と交差点です。その生成物は呼び出し側で消します。
        /// 外れた道路の GmlID を <see cref="Changed"/> の道路が引き継いでいることがあります。
        /// </summary>
        public IReadOnlyList<RnRoadBase> Removed { get; }

        /// <summary> 延ばした道路、または交差点から足した道路です。交差点を置いたときは null です。 </summary>
        public RnRoad AddedRoad { get; }

        /// <summary> 置いた交差点です。道路を延ばした・足したときは null です。 </summary>
        public RnIntersection AddedIntersection { get; }

        internal RoadAddResult(IReadOnlyList<RnRoadBase> changed, IReadOnlyList<RnRoadBase> removed, RnRoad addedRoad, RnIntersection addedIntersection)
        {
            Changed = changed;
            Removed = removed;
            AddedRoad = addedRoad;
            AddedIntersection = addedIntersection;
        }
    }

    /// <summary>
    /// 道路ネットワークに、アプリの実行中に道路と交差点を足すための公開窓口です。
    /// 書き換えるのはネットワークのデータだけです。メッシュの作り直しと生成物の破棄は、呼び出し側で <see cref="RuntimeRoadReproducer"/> などを使って行います。
    /// 起点は作ったときのネットワークから探します。このクラスを通さずにネットワークを書き換えたときや、足す処理が例外で止まったときは、作り直してください。
    /// </summary>
    public sealed class RuntimeRoadAdder
    {
        private readonly RoadNetworkAddSystemContext context;
        private int generation;
        private IReadOnlyList<RoadAddAnchor> anchors;
        private bool isBroken;

        /// <summary>
        /// 起点を探すためのスケルトンを、ネットワーク全体について作ります。
        /// このとき全道路で RnRoadGroup を作るため、道路の向きがそろえ直されます。
        /// </summary>
        public RuntimeRoadAdder(RnModel model)
        {
            if (model == null)
                throw new ArgumentNullException(nameof(model));
            context = new RoadNetworkAddSystemContext(model);
        }

        /// <summary> 今の起点の一覧です。 </summary>
        public IReadOnlyList<RoadAddAnchor> Anchors
        {
            get
            {
                ThrowIfBroken();
                return anchors ??= CreateAnchors();
            }
        }

        /// <summary>
        /// 行き止まりの端を延ばします。延ばした道路の GmlID は元のままです。
        /// </summary>
        /// <param name="deadEnd">種類が <see cref="RoadAddAnchorKind.DeadEnd"/> の起点</param>
        /// <param name="points">起点の先に続く点（ワールド座標）。y もそのまま道路の高さに使います</param>
        public RoadAddResult ExtendRoad(RoadAddAnchor deadEnd, IReadOnlyList<Vector3> points)
        {
            ValidateAnchor(deadEnd, RoadAddAnchorKind.DeadEnd, nameof(deadEnd));
            ValidatePoints(points);
            return Mutate(() =>
            {
                var edge = deadEnd.DeadEnd;
                var road = RnRoadAdder.ExtendRoad(edge, CreateSpline(edge.center, edge.forward, points));
                var changed = new List<RnRoadBase> { road };
                context.RefreshAfterRoadAdded(changed);
                return new RoadAddResult(changed, Array.Empty<RnRoadBase>(), road, null);
            });
        }

        /// <summary>
        /// 交差点の空いた辺から、新しい道路を出します。
        /// </summary>
        /// <param name="intersectionEdge">種類が <see cref="RoadAddAnchorKind.IntersectionEdge"/> の起点</param>
        /// <param name="points">起点の先に続く点（ワールド座標）。y もそのまま道路の高さに使います</param>
        /// <param name="newRoadGmlId">新しい道路に付ける GmlID。ネットワークの道路と交差点で使われていないものにします。交差点には付けません</param>
        public RoadAddResult AddRoad(RoadAddAnchor intersectionEdge, IReadOnlyList<Vector3> points, string newRoadGmlId)
        {
            ValidateAnchor(intersectionEdge, RoadAddAnchorKind.IntersectionEdge, nameof(intersectionEdge));
            ValidatePoints(points);
            ValidateGmlId(newRoadGmlId, nameof(newRoadGmlId));
            return Mutate(() =>
            {
                var edge = intersectionEdge.IntersectionEdge;
                var added = RnRoadAdder.AddRoadAlongSpline(context.RoadNetwork, edge, CreateSpline(edge.center, edge.forward, points), out var road);
                // 交差点側の端を交差点へ併合したあとに付ける。先に付けると交差点にも写る。
                road.AddTarget(null, new RnCityObjectGroupKey(newRoadGmlId));
                context.RefreshAfterRoadAdded(added);
                // 交差点のトラックが増えると、つながる既存の道路の矢印も変わるため、作り直す対象に入れる
                var changed = added
                    .Concat(added.OfType<RnIntersection>().SelectMany(i => i.GetNeighborRoads()))
                    .Where(r => r != null)
                    .Distinct()
                    .ToList();
                return new RoadAddResult(changed, Array.Empty<RnRoadBase>(), road, null);
            });
        }

        /// <summary>
        /// 行き止まりの先に十字の交差点を置きます。
        /// </summary>
        /// <param name="deadEnd">種類が <see cref="RoadAddAnchorKind.DeadEnd"/> の起点</param>
        /// <param name="newIntersectionGmlId">新しい交差点に付ける GmlID。ネットワークの道路と交差点で使われていないものにします</param>
        public RoadAddResult AddIntersection(RoadAddAnchor deadEnd, string newIntersectionGmlId)
        {
            ValidateAnchor(deadEnd, RoadAddAnchorKind.DeadEnd, nameof(deadEnd));
            ValidateGmlId(newIntersectionGmlId, nameof(newIntersectionGmlId));
            return Mutate(() =>
            {
                var edge = deadEnd.DeadEnd;
                var edgeInfo = new RnRoadEdgeMaker(edge.road.Roads[0]).Execute(edge);
                var intersection = RnIntersectionAdder.AddIntersection(context.RoadNetwork, edgeInfo, TIntersectionType.None, out var road);
                intersection.AddTarget(null, new RnCityObjectGroupKey(newIntersectionGmlId));
                context.RefreshAfterIntersectionAdded(intersection, road);

                var changed = intersection.GetNeighborRoads().Distinct().Append(intersection).ToList();
                var removed = context.RoadNetwork.Roads.Contains(road) ? Array.Empty<RnRoadBase>() : new RnRoadBase[] { road };
                return new RoadAddResult(changed, removed, null, intersection);
            });
        }

        private IReadOnlyList<RoadAddAnchor> CreateAnchors()
        {
            var skeleton = context.SkeletonData;
            var deadEnds = skeleton.Roads
                .SelectMany(r => r.ExtensibleEdges)
                .Select(e => new RoadAddAnchor(this, generation, e));
            var intersectionEdges = skeleton.Intersections
                .SelectMany(i => i.ExtensibleEdges)
                .Select(e => new RoadAddAnchor(this, generation, e));
            return deadEnds.Concat(intersectionEdges).ToList();
        }

        // 足すと起点が変わるので、前の起点を使えなくする。途中で失敗するとネットワークとスケルトンが食い違うので、このインスタンスごと使えなくする。
        private RoadAddResult Mutate(Func<RoadAddResult> add)
        {
            generation++;
            anchors = null;
            try
            {
                return add();
            }
            catch
            {
                isBroken = true;
                throw;
            }
        }

        private void ThrowIfBroken()
        {
            if (isBroken)
                throw new InvalidOperationException("A previous add failed and the road network may be partially modified. Create a new RuntimeRoadAdder.");
        }

        private void ValidateAnchor(RoadAddAnchor anchor, RoadAddAnchorKind kind, string paramName)
        {
            ThrowIfBroken();
            if (anchor.Owner != this || anchor.Generation != generation)
                throw new ArgumentException("The anchor is not one of the current Anchors of this RuntimeRoadAdder.", paramName);
            if (anchor.Kind != kind)
                throw new ArgumentException($"The anchor kind must be {kind}, but was {anchor.Kind}.", paramName);
        }

        private static void ValidatePoints(IReadOnlyList<Vector3> points)
        {
            if (points == null)
                throw new ArgumentNullException(nameof(points));
            if (points.Count == 0)
                throw new ArgumentException("At least one point is required.", nameof(points));
        }

        // 生成物は GmlID で道路と結びつくため、使用済みの GmlID を付けると、作り直したときに別の道路の生成物を上書きする。
        private void ValidateGmlId(string gmlId, string paramName)
        {
            if (string.IsNullOrEmpty(gmlId))
                throw new ArgumentException("GmlID must not be empty.", paramName);
            var key = new RnCityObjectGroupKey(gmlId);
            var network = context.RoadNetwork;
            if (network.Roads.Cast<RnRoadBase>().Concat(network.Intersections).Any(r => r.TargetGroupKeys.Contains(key)))
                throw new ArgumentException($"GmlID {gmlId} is already used by a road or an intersection in the network.", paramName);
        }

        private static Spline CreateSpline(Vector3 start, Vector3 forward, IReadOnlyList<Vector3> points)
        {
            var spline = new Spline();
            var core = new SplineEditorCore(spline);
            core.AddStartKnot(start, forward);
            foreach (var point in points)
            {
                core.AddKnotAtT(point, 1f);
            }
            return spline;
        }
    }
}
