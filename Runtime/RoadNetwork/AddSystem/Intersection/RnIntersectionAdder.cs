using PLATEAU.RoadNetwork.Structure;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PLATEAU.RoadNetwork.AddSystem
{
    /// <summary>
    /// T字路のときの切り欠き方向
    /// </summary>
    enum TIntersectionType
    {
        Left = 0,
        Right = 1,
        Front = 2,
        None = 3,
    }

    /// <summary>
    /// 交差点作成に必要なジオメトリ情報をまとめた構造体
    /// </summary>
    internal struct IntersectionGeometryData
    {
        public RnRoad Road;
        public Vector3 Forward;
        public Vector3 Right;
        public RnPoint FirstPoint;
        public RnPoint LastPoint;
        public float BorderLength;
        public float LeftSideWalkEdgeLength;
        public float RightSideWalkEdgeLength;
        public float LongerSideWalkEdgeLength;
        public RnPoint LeftSideWalkOuterPoint;
        public RnPoint RightSideWalkOuterPoint;
        public bool IsRoadPrev;
    }

    /// <summary>
    /// 行き止まりの道路の先に交差点を置く。
    /// </summary>
    internal static class RnIntersectionAdder
    {
        /// <summary>
        /// 交差点を実際に作成し、RoadNetworkに追加する
        /// </summary>
        /// <param name="intersectionType">T字路の切り欠き方向 (Crossの場合はNone)</param>
        /// <param name="road">交差点を置いた道路。分割されてネットワークから外れていることがある</param>
        public static RnIntersection AddIntersection(RnModel network, RoadEdgeInfo edgeInfo, TIntersectionType intersectionType, out RnRoad road)
        {
            var data = CreateIntersectionGeometryData(edgeInfo);

            // 交差点本体の作成
            var intersection = ConstructIntersection(network, data, intersectionType);

            // 交差点をネットワークに紐付け
            AttachIntersectionToRoadNetwork(intersection, data);

            road = data.Road;
            return intersection;
        }

        /// <summary>
        /// 交差点作成に必要なジオメトリデータをまとめて取得
        /// </summary>
        public static IntersectionGeometryData CreateIntersectionGeometryData(RoadEdgeInfo edgeInfo)
        {
            var roadGroup = edgeInfo.Edge.road;
            var road = roadGroup.Roads[0];

            // 全体的な方向情報
            var isRoadPrev = edgeInfo.Edge.isPrev;
            var forward = edgeInfo.Edge.forward.normalized;
            var right = Quaternion.AngleAxis(90f, Vector3.up) * forward;

            // 道路の左右端点を取得
            var firstPoint = GetEdgePoint(road, useLeftWay: true, isRoadPrev);
            var lastPoint = GetEdgePoint(road, useLeftWay: false, isRoadPrev);

            // 向きが逆なら順番を入れ替える
            if (!isRoadPrev) (lastPoint, firstPoint) = (firstPoint, lastPoint);

            // 歩道のエッジとその長さを取得
            var leftSideWalkEdge = edgeInfo.LeftSideWalkEdge.Edge;
            var rightSideWalkEdge = edgeInfo.RightSideWalkEdge.Edge;
            float leftSideWalkEdgeLength = leftSideWalkEdge == null ? 0f : leftSideWalkEdge.CalcLength();
            float rightSideWalkEdgeLength = rightSideWalkEdge == null ? 0f : rightSideWalkEdge.CalcLength();
            float borderLength = Vector3.Distance(firstPoint.Vertex, lastPoint.Vertex);

            // より長い歩道エッジ長
            float longerSideWalkEdgeLength = Math.Max(leftSideWalkEdgeLength, rightSideWalkEdgeLength);

            // 歩道の外側点を取得。歩道がない側は、道路のその側の端に置く。
            // firstPoint は交差点から見て右の端、lastPoint は左の端。道路の始点側では、道路の左右が交差点から見た左右と逆になる
            var roadLeftEnd = isRoadPrev ? firstPoint : lastPoint;
            var roadRightEnd = isRoadPrev ? lastPoint : firstPoint;
            var roadRight = isRoadPrev ? -right : right;
            var leftSideWalkOuterPoint = edgeInfo.LeftSideWalkEdge.SideWalk == null
                ? new RnPoint(roadLeftEnd.Vertex - roadRight * leftSideWalkEdgeLength)
                : (edgeInfo.LeftSideWalkEdge.IsOutsidePrev
                    ? edgeInfo.LeftSideWalkEdge.SideWalk.OutsideWay.LineString.Points.First()
                    : edgeInfo.LeftSideWalkEdge.SideWalk.OutsideWay.LineString.Points.Last());

            var rightSideWalkOuterPoint = edgeInfo.RightSideWalkEdge.SideWalk == null
                ? new RnPoint(roadRightEnd.Vertex + roadRight * rightSideWalkEdgeLength)
                : (edgeInfo.RightSideWalkEdge.IsOutsidePrev
                    ? edgeInfo.RightSideWalkEdge.SideWalk.OutsideWay.LineString.Points.First()
                    : edgeInfo.RightSideWalkEdge.SideWalk.OutsideWay.LineString.Points.Last());

            // 逆向きの場合は再度スワップ
            if (isRoadPrev)
            {
                (leftSideWalkOuterPoint, rightSideWalkOuterPoint) = (rightSideWalkOuterPoint, leftSideWalkOuterPoint);
                (leftSideWalkEdgeLength, rightSideWalkEdgeLength) = (rightSideWalkEdgeLength, leftSideWalkEdgeLength);
            }

            return new IntersectionGeometryData
            {
                Road = road,
                Forward = forward,
                Right = right,
                FirstPoint = firstPoint,
                LastPoint = lastPoint,
                BorderLength = borderLength,
                LeftSideWalkEdgeLength = leftSideWalkEdgeLength,
                RightSideWalkEdgeLength = rightSideWalkEdgeLength,
                LongerSideWalkEdgeLength = longerSideWalkEdgeLength,
                LeftSideWalkOuterPoint = leftSideWalkOuterPoint,
                RightSideWalkOuterPoint = rightSideWalkOuterPoint,
                IsRoadPrev = isRoadPrev,
            };
        }

        /// <summary>
        /// 交差点を構築する (Cross/Tを切り替え)
        /// </summary>
        private static RnIntersection ConstructIntersection(RnModel network, IntersectionGeometryData data, TIntersectionType intersectionType)
        {
            RnIntersection intersection;
            if (intersectionType == TIntersectionType.None)
            {
                intersection = CreateCrossIntersection(network, data);
            }
            else
            {
                intersection = CreateTIntersection(network, data, intersectionType);
            }

            // 隣接道路がある輪郭を追加
            var isRoadPrev = data.IsRoadPrev;
            foreach (var roadBorder in data.Road.MainLanes.Select(l => isRoadPrev ^ l.IsReversed ? l.PrevBorder : l.NextBorder))
            {
                intersection.AddEdge(data.Road, roadBorder);
            }

            // エッジを時計回りに並び替え
            intersection.Align();

            // ネットワークに追加
            network.AddIntersection(intersection);
            return intersection;
        }

        /// <summary>
        /// 交差点を道路ネットワークに接続し、切り分け・歩道等を調整
        /// </summary>
        private static void AttachIntersectionToRoadNetwork(RnIntersection intersection, IntersectionGeometryData data)
        {
            var road = data.Road;
            bool isRoadPrev = data.IsRoadPrev;

            // 逆側交差点を一時的に切り離す
            var oppositeIntersection = (RnIntersection)(isRoadPrev ? road.Next : road.Prev);
            if (isRoadPrev)
                road.SetPrevNext(intersection, null);
            else
                road.SetPrevNext(null, intersection);

            // 横断歩道を追加するために道路側の拡張を試みる
            var option = new RnModelEx.CalibrateIntersectionBorderOption();
            bool sliceResult = road.ParentModel.TrySliceRoadHorizontalNearByBorder(
                road,
                option,
                out var prevRoad,
                out var centerRoad,
                out var nextRoad
            );

            if (sliceResult && (prevRoad != null || nextRoad != null))
            {
                if (isRoadPrev)
                {
                    prevRoad?.TryMerge2NeighborIntersection(RnLaneBorderType.Prev);
                }
                else
                {
                    nextRoad?.TryMerge2NeighborIntersection(RnLaneBorderType.Next);
                }
            }

            // 隣接関係を復元
            if (isRoadPrev)
                centerRoad.SetPrevNext(intersection, oppositeIntersection);
            else
                centerRoad.SetPrevNext(oppositeIntersection, intersection);

            oppositeIntersection?.ReplaceNeighbor(road, centerRoad);

            intersection.ClearTargets();
        }

        /// <summary>
        /// Cross 交差点の形状を生成
        /// </summary>
        private static RnIntersection CreateCrossIntersection(RnModel network, IntersectionGeometryData data)
        {
            var intersection = new RnIntersection();
            var exteriorPoints = CalcExteriorPoints(
                data.Forward,
                data.Right,
                data.FirstPoint,
                data.LastPoint,
                data.BorderLength,
                data.LeftSideWalkEdgeLength,
                data.RightSideWalkEdgeLength,
                data.LongerSideWalkEdgeLength,
                data.LeftSideWalkOuterPoint,
                data.RightSideWalkOuterPoint,
                TIntersectionType.None
            );

            // 4辺分、各4点ずつ歩道生成 (合計16点)
            for (int i = 0; i < 15; i += 4)
            {
                var startWay = new RnWay(new RnLineString(new List<RnPoint>()
                    { exteriorPoints[i], exteriorPoints[i + 1] }));
                var endWay = new RnWay(new RnLineString(new List<RnPoint>()
                    { exteriorPoints[i + 2], exteriorPoints[i + 3] }));
                var insideWay = new RnWay(new RnLineString(new List<RnPoint>()
                    { exteriorPoints[i + 3], exteriorPoints[i] }));
                var outsideWay = new RnWay(new RnLineString(new List<RnPoint>()
                    { exteriorPoints[i + 1], exteriorPoints[i + 2] }));

                var sideWalk = RnSideWalk.Create(intersection, outsideWay, insideWay, startWay, endWay);
                intersection.AddSideWalk(sideWalk);
                network.AddSideWalk(sideWalk);
            }

            // 輪郭作成
            for (int i = 0; i < 15; i += 4)
            {
                var borderWay = new RnWay(
                    new RnLineString(new List<RnPoint>()
                        { exteriorPoints[i + 3], exteriorPoints[(i + 4) % 16] }));
                var nonBorderWay = new RnWay(
                    new RnLineString(new List<RnPoint>()
                        { exteriorPoints[i], exteriorPoints[i + 3] }));

                // 隣接道路がある輪郭は別途 (i=12) で追加するので除外
                if (i != 12)
                    intersection.AddEdge(null, borderWay);

                intersection.AddEdge(null, nonBorderWay);
            }

            return intersection;
        }

        /// <summary>
        /// T字路の形状を生成
        /// </summary>
        private static RnIntersection CreateTIntersection(RnModel network, IntersectionGeometryData data, TIntersectionType intersectionType)
        {
            var intersection = new RnIntersection();
            var exteriorPoints = CalcExteriorPoints(
                data.Forward,
                data.Right,
                data.FirstPoint,
                data.LastPoint,
                data.BorderLength,
                data.LeftSideWalkEdgeLength,
                data.RightSideWalkEdgeLength,
                data.LongerSideWalkEdgeLength,
                data.LeftSideWalkOuterPoint,
                data.RightSideWalkOuterPoint,
                intersectionType
            );

            // 3辺分、各4点ずつ歩道生成 (合計12点)
            for (int i = 0; i < 11; i += 4)
            {
                var startWay = new RnWay(new RnLineString(new List<RnPoint>()
                    { exteriorPoints[i], exteriorPoints[i + 1] }));
                var endWay = new RnWay(new RnLineString(new List<RnPoint>()
                    { exteriorPoints[i + 2], exteriorPoints[i + 3] }));
                var insideWay = new RnWay(new RnLineString(new List<RnPoint>()
                    { exteriorPoints[i + 3], exteriorPoints[i] }));
                var outsideWay = new RnWay(new RnLineString(new List<RnPoint>()
                    { exteriorPoints[i + 1], exteriorPoints[i + 2] }));

                var sideWalk = RnSideWalk.Create(intersection, outsideWay, insideWay, startWay, endWay);
                intersection.AddSideWalk(sideWalk);
                network.AddSideWalk(sideWalk);
            }

            // 輪郭作成
            for (int i = 0; i < 11; i += 4)
            {
                var borderWay = new RnWay(new RnLineString(new List<RnPoint>()
                    { exteriorPoints[i + 3], exteriorPoints[(i + 4) % 12] }));
                var nonBorderWay = new RnWay(new RnLineString(new List<RnPoint>()
                    { exteriorPoints[i], exteriorPoints[i + 3] }));

                // 隣接道路がある輪郭は別途 (i=8) で追加するので除外
                if (i != 8)
                    intersection.AddEdge(null, borderWay);

                intersection.AddEdge(null, nonBorderWay);
            }

            return intersection;
        }

        /// <summary>
        /// 道路の左右どちらかのWayから、先端となるRnPointを取得
        /// </summary>
        private static RnPoint GetEdgePoint(RnRoad road, bool useLeftWay, bool isRoadPrev)
        {
            var way = useLeftWay ? road.GetLeftWayOfLanes() : road.GetRightWayOfLanes();
            return isRoadPrev ^ (useLeftWay ? road.MainLanes[0].IsReversed : road.MainLanes.Last().IsReversed) ^ way.IsReversed
                ? way.LineString.Points.First()
                : way.LineString.Points.Last();
        }

        /// <summary>
        /// 交差点周りの外輪郭を構成する座標列を取得する
        /// (T字路の場合、指定された方向を切り欠く)
        /// </summary>
        /// <param name="forward">道路の進行方向</param>
        /// <param name="right">道路進行方向に対して垂直右方向ベクトル</param>
        /// <param name="firstPoint">左端の始点</param>
        /// <param name="lastPoint">右端の終点</param>
        /// <param name="borderLength">道路の境界長</param>
        /// <param name="leftSideWalkEdgeLength">左歩道の幅</param>
        /// <param name="rightSideWalkEdgeLength">右歩道の幅</param>
        /// <param name="longerSideWalkEdgeLength">左右どちらか長い方の歩道幅</param>
        /// <param name="leftSideWalkOuterPoint">左歩道外側の始端点</param>
        /// <param name="rightSideWalkOuterPoint">右歩道外側の終端点</param>
        /// <param name="intersectionType">T字路の切り欠き方向 (Crossの場合はNone)</param>
        /// <returns></returns>
        public static List<RnPoint> CalcExteriorPoints(
            Vector3 forward,
            Vector3 right,
            RnPoint firstPoint,
            RnPoint lastPoint,
            float borderLength,
            float leftSideWalkEdgeLength,
            float rightSideWalkEdgeLength,
            float longerSideWalkEdgeLength,
            RnPoint leftSideWalkOuterPoint,
            RnPoint rightSideWalkOuterPoint,
            TIntersectionType intersectionType
        )
        {
            var exteriorPoints = new List<RnPoint>();

            // 1. Start (firstPoint)
            exteriorPoints.Add(firstPoint);
            exteriorPoints.Add(rightSideWalkOuterPoint);

            // 2. 前方/右側に歩道分・交差点分進んでいく (交互に座標を追加)
            var pos = rightSideWalkOuterPoint.Vertex;
            pos += (forward + right) * 3f;
            if (intersectionType != TIntersectionType.Right)
                exteriorPoints.Add(new RnPoint(pos));

            pos += forward * longerSideWalkEdgeLength;
            if (intersectionType != TIntersectionType.Right)
                exteriorPoints.Add(new RnPoint(pos));

            pos += forward * borderLength;
            if (intersectionType != TIntersectionType.Right)
                exteriorPoints.Add(new RnPoint(pos));

            pos += forward * longerSideWalkEdgeLength;
            if (intersectionType != TIntersectionType.Right)
                exteriorPoints.Add(new RnPoint(pos));

            // 3. 前方から左へ折れる
            pos += (forward - right) * 3f;
            if (intersectionType != TIntersectionType.Front)
                exteriorPoints.Add(new RnPoint(pos));

            pos -= right * leftSideWalkEdgeLength;
            if (intersectionType != TIntersectionType.Front)
                exteriorPoints.Add(new RnPoint(pos));

            pos -= right * borderLength;
            if (intersectionType != TIntersectionType.Front)
                exteriorPoints.Add(new RnPoint(pos));

            pos -= right * rightSideWalkEdgeLength;
            if (intersectionType != TIntersectionType.Front)
                exteriorPoints.Add(new RnPoint(pos));

            // 4. 後方から左へ折れる
            pos += (-forward - right) * 3f;
            if (intersectionType != TIntersectionType.Left)
                exteriorPoints.Add(new RnPoint(pos));

            pos += (-forward) * longerSideWalkEdgeLength;
            if (intersectionType != TIntersectionType.Left)
                exteriorPoints.Add(new RnPoint(pos));

            pos += (-forward) * borderLength;
            if (intersectionType != TIntersectionType.Left)
                exteriorPoints.Add(new RnPoint(pos));

            pos += (-forward) * longerSideWalkEdgeLength;
            if (intersectionType != TIntersectionType.Left)
                exteriorPoints.Add(new RnPoint(pos));

            // 5. 最後に左歩道外側とLastPointを追加
            exteriorPoints.Add(leftSideWalkOuterPoint);
            exteriorPoints.Add(lastPoint);

            // 頂点の順番を逆転させて時計回りにする
            exteriorPoints.Reverse();

            return exteriorPoints;
        }
    }
}
