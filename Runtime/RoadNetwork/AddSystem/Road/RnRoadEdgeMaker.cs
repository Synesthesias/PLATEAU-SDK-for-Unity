using PLATEAU.RoadNetwork.Structure;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PLATEAU.RoadNetwork.AddSystem
{
    internal struct SideWalkEdgeInfo
    {
        public bool IsInsidePrev;
        public bool IsOutsidePrev;
        public RnSideWalk SideWalk;
        public RnWay Edge;
        public bool IsStartEdge;
    }

    internal struct RoadEdgeInfo
    {
        public ExtensibleRoadEdge Edge;
        public SideWalkEdgeInfo LeftSideWalkEdge;
        public SideWalkEdgeInfo RightSideWalkEdge;
    }

    /// <summary>
    /// 新しく道路・交差点を接続するためのエッジを作成するクラス
    /// 道路の中心線に対しエッジを垂直になるように整形し、歩道のエッジが存在しない場合生成する。
    /// </summary>
    internal class RnRoadEdgeMaker : RnRoadEdgeMakerBase<RnRoad>
    {
        /// <summary> 都市モデルから作った道路では、同じ位置の点が、わずかにずれた別の点になっていることがある（m） </summary>
        private const float SamePointThreshold = 0.1f;

        RnRoad target;

        public RnRoadEdgeMaker(RnRoad target)
        {
            this.target = target;
        }

        public RoadEdgeInfo Execute(ExtensibleRoadEdge extensibleEdge)
        {
            var road = extensibleEdge.road.Roads[0];
            var scannedLineStrings = new Dictionary<RnLineString, (RnPoint oldEdgePoint, RnPoint newEdgePoint)>();
            var edgeCenter = extensibleEdge.center;
            var edgeDirection = Vector3.Cross(extensibleEdge.forward, Vector3.up);
            // TODO: 端点取得の関数化
            Vector3 oldEdgeCenter;
            {
                var way = road.GetLeftWayOfLanes();
                oldEdgeCenter = extensibleEdge.isPrev ^ road.MainLanes[0].IsReversed ^ way.IsReversed ? way.LineString.Points.First().Vertex : way.LineString.Points.Last().Vertex;
            }
            Vector3 oldEdgeDirection;
            {
                var way = road.GetRightWayOfLanes();
                var secondPoint = extensibleEdge.isPrev ^ road.MainLanes.Last().IsReversed ^ way.IsReversed ? way.LineString.Points.First().Vertex : way.LineString.Points.Last().Vertex;
                oldEdgeDirection = secondPoint - oldEdgeCenter;
            }

            var sideWalks = new List<RnSideWalk>();
            var leftSideWalk = FindLeftEdgeSideWalk(road, extensibleEdge.isPrev, out var isLeftInsidePrev, out var isLeftOutsidePrev, out var isLeftStartEdge);
            if (leftSideWalk != null)
            {
                sideWalks.Add(leftSideWalk);
            }
            var rightSideWalk = FindRightEdgeSideWalk(road, extensibleEdge.isPrev, out var isRightInsidePrev, out var isRightOutsidePrev, out var isRightStartEdge);
            if (rightSideWalk != null)
            {
                sideWalks.Add(rightSideWalk);
            }

            foreach (var lane in road.AllLanesWithMedian)
            {
                var oldEdgePoints = new List<RnPoint>();
                var newEdgePoints = new List<RnPoint>();

                foreach (var way in new[] { lane.LeftWay, lane.RightWay })
                {
                    var isPrev = extensibleEdge.isPrev ^ way.IsReversed ^ lane.IsReversed;

                    RnPoint oldEdgePoint = null;
                    RnPoint newEdgePoint = null;
                    if (!scannedLineStrings.ContainsKey(way.LineString))
                    {
                        AlignWayEdge(way.LineString.Points, oldEdgeCenter, oldEdgeDirection, edgeCenter, edgeDirection, out oldEdgePoint, out newEdgePoint, isPrev);
                        scannedLineStrings.Add(way.LineString, (oldEdgePoint, newEdgePoint));
                    }
                    else
                    {
                        (oldEdgePoint, newEdgePoint) = scannedLineStrings[way.LineString];
                    }

                    if (oldEdgePoint != null)
                        oldEdgePoints.Add(oldEdgePoint);
                    if (newEdgePoint != null)
                        newEdgePoints.Add(newEdgePoint);
                }

                if (oldEdgePoints.Count == 0 || newEdgePoints.Count == 0)
                {
                    continue;
                }

                // ボーダー再構築
                foreach (var laneBorderType in new List<RnLaneBorderType> { RnLaneBorderType.Prev, RnLaneBorderType.Next })
                {
                    if (lane.GetBorder(laneBorderType) == null || !lane.GetBorder(laneBorderType).Contains(oldEdgePoints.Last()))
                        continue;
                    lane.SetBorder(laneBorderType, new RnWay(new RnLineString(newEdgePoints)));
                }
            }

            var sideWalkEdgeAligner = new RnSideWalkEdgeAligner(oldEdgeCenter, oldEdgeDirection, edgeCenter, edgeDirection);
            sideWalkEdgeAligner.Execute(road, leftSideWalk, scannedLineStrings, isLeftInsidePrev, isLeftOutsidePrev, isLeftStartEdge, true, extensibleEdge.isPrev);
            sideWalkEdgeAligner.Execute(road, rightSideWalk, scannedLineStrings, isRightInsidePrev, isRightOutsidePrev, isRightStartEdge, false, extensibleEdge.isPrev);

            var edgeInfo = new RoadEdgeInfo();
            edgeInfo.Edge = RnRoadSkeleton.FindExtensibleEdge(extensibleEdge.road, RnRoadSkeleton.CreateCenterSpline(extensibleEdge.road)).First(e => e.isPrev == extensibleEdge.isPrev);

            if (leftSideWalk != null)
                edgeInfo.LeftSideWalkEdge = new SideWalkEdgeInfo
                {
                    IsInsidePrev = isLeftInsidePrev,
                    IsOutsidePrev = isLeftOutsidePrev,
                    SideWalk = leftSideWalk,
                    Edge = isLeftStartEdge ? leftSideWalk.StartEdgeWay : leftSideWalk.EndEdgeWay,
                    IsStartEdge = isLeftStartEdge
                };

            if (rightSideWalk != null)
                edgeInfo.RightSideWalkEdge = new SideWalkEdgeInfo
                {
                    IsInsidePrev = isRightInsidePrev,
                    IsOutsidePrev = isRightOutsidePrev,
                    SideWalk = rightSideWalk,
                    Edge = isRightStartEdge ? rightSideWalk.StartEdgeWay : rightSideWalk.EndEdgeWay,
                    IsStartEdge = isRightStartEdge
                };

            return edgeInfo;
        }

        private static RnPoint GetLeftEdgePoint(RnRoad road, bool isPrev)
        {
            var way = road.GetLeftWayOfLanes();
            return isPrev ^ road.MainLanes.First().IsReversed ^ way.IsReversed ? way.LineString.Points.First() : way.LineString.Points.Last();
        }

        private static RnPoint GetRightEdgePoint(RnRoad road, bool isPrev)
        {
            var way = road.GetRightWayOfLanes();
            return isPrev ^ road.MainLanes.Last().IsReversed ^ way.IsReversed ? way.LineString.Points.First() : way.LineString.Points.Last();
        }

        /// <summary>
        /// 内側の線が、車線の端の点で終わる歩道を取得する。
        /// 行き止まりを回り込む歩道（端の点を線の途中で通る歩道と、反対側の端の点も通る歩道）は、線の端を延ばすと道路を覆ってしまうため含めない。
        /// </summary>
        private static RnSideWalk FindSideWalkEndingAt(IEnumerable<RnSideWalk> sideWalks, RnPoint edgePoint, RnPoint oppositeEdgePoint)
        {
            return sideWalks.FirstOrDefault(sideWalk =>
            {
                var points = sideWalk.InsideWay.LineString.Points;
                return (points.First() == edgePoint || points.Last() == edgePoint) && !points.Any(p => Vector3.Distance(p.Vertex, oppositeEdgePoint.Vertex) < SamePointThreshold);
            });
        }

        /// <summary>
        /// 左側の歩道のうち、端に存在するものを取得する
        /// </summary>
        /// <returns></returns>
        private RnSideWalk FindLeftEdgeSideWalk(RnRoad road, bool isPrev, out bool isInsidePrev, out bool isOutsidePrev, out bool isStartEdge)
        {
            var sideWalks = road.SideWalks;
            var edgePoint = GetLeftEdgePoint(road, isPrev);
            var sideWalk = FindSideWalkEndingAt(sideWalks, edgePoint, GetRightEdgePoint(road, isPrev));

            if (sideWalk == null)
            {
                isInsidePrev = false;
                isOutsidePrev = false;
                isStartEdge = false;
                return null;
            }

            // 内側Wayの端点はもっとも左のレーンのWayの端点と一致するはず
            isInsidePrev = sideWalk.InsideWay.LineString.Points.First() == edgePoint;

            isStartEdge = isInsidePrev ^ sideWalk.InsideWay.IsReversed;

            // HACK: 外側Wayの向きは無理やり判定
            var edge = isStartEdge ? sideWalk.StartEdgeWay : sideWalk.EndEdgeWay;
            isOutsidePrev =
                sideWalk.OutsideWay.LineString.Points.First() == edgePoint ||
                sideWalk.OutsideWay.LineString.Points.First() == (isInsidePrev ? sideWalk.InsideWay.LineString.Points.First() : sideWalk.InsideWay.LineString.Points.Last()) ||
                (edge != null && edge.LineString.Points.Contains(sideWalk.OutsideWay.LineString.Points.First()));

            return sideWalk;
        }

        /// <summary>
        /// 右側の歩道のうち、端に存在するものを取得する
        /// </summary>
        /// <returns></returns>
        private RnSideWalk FindRightEdgeSideWalk(RnRoad road, bool isPrev, out bool isInsidePrev, out bool isOutsidePrev, out bool isStartEdge)
        {
            var sideWalks = road.SideWalks;
            var edgePoint = GetRightEdgePoint(road, isPrev);
            var sideWalk = FindSideWalkEndingAt(sideWalks, edgePoint, GetLeftEdgePoint(road, isPrev));

            if (sideWalk == null)
            {
                isInsidePrev = false;
                isOutsidePrev = false;
                isStartEdge = false;
                return null;
            }

            // 内側Wayの端点はもっとも右のレーンのWayの端点と一致するはず
            isInsidePrev = sideWalk.InsideWay.LineString.Points.First() == edgePoint;

            isStartEdge = isInsidePrev ^ sideWalk.InsideWay.IsReversed;

            // HACK: 外側Wayの向きは無理やり判定
            var edge = isStartEdge ? sideWalk.StartEdgeWay : sideWalk.EndEdgeWay;
            isOutsidePrev =
                sideWalk.OutsideWay.LineString.Points.First() == edgePoint ||
                sideWalk.OutsideWay.LineString.Points.First() == (isInsidePrev ? sideWalk.InsideWay.LineString.Points.First() : sideWalk.InsideWay.LineString.Points.Last()) ||
                (edge != null && edge.LineString.Points.Contains(sideWalk.OutsideWay.LineString.Points.First()));

            return sideWalk;
        }
    }
}
