using PLATEAU.RoadNetwork.Structure;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Splines;

namespace PLATEAU.RoadNetwork.AddSystem
{
    /// <summary>
    /// スプラインに沿って、行き止まりの道路を延ばす、または交差点から道路を足す。
    /// </summary>
    internal static class RnRoadAdder
    {
        /// <summary>
        /// 行き止まりの端を、スプラインに沿って延ばす。
        /// </summary>
        /// <returns>延ばした道路</returns>
        public static RnRoad ExtendRoad(ExtensibleRoadEdge edge, Spline spline)
        {
            var road = edge.road.Roads[0];
            var edgeInfo = new RnRoadEdgeMaker(road).Execute(edge);
            ExtendRoadAlongSpline(edgeInfo, spline);
            return road;
        }

        /// <summary>
        /// Splineに沿って道路を拡張する。
        /// </summary>
        /// <param name="targetRoad"></param>
        /// <param name="spline"></param>
        private static void ExtendRoadAlongSpline(RoadEdgeInfo edgeInfo, Spline spline)
        {
            var road = edgeInfo.Edge.road.Roads[0];

            var scannedLineStrings = new HashSet<RnLineString>();

            foreach (var lane in road.AllLanesWithMedian)
            {
                // var oldEdgePoints = new List<RnPoint>();
                // var newEdgePoints = new List<RnPoint>();
                // int i = 0;
                foreach (var way in new[] { lane.LeftWay, lane.RightWay })
                {
                    if (!scannedLineStrings.Contains(way.LineString))
                    {
                        ExtendPointsAlongSpline(way.LineString.Points, spline, edgeInfo.Edge.isPrev ^ lane.IsReversed ^ way.IsReversed);
                        scannedLineStrings.Add(way.LineString);
                    }
                }

                var newEdge = new RnWay(new RnLineString(new List<RnPoint> {
                    edgeInfo.Edge.isPrev ^ lane.IsReversed ^ lane.RightWay.IsReversed ? lane.RightWay.LineString.Points.First() : lane.RightWay.LineString.Points.Last(),
                    edgeInfo.Edge.isPrev ^ lane.IsReversed ^ lane.LeftWay.IsReversed ? lane.LeftWay.LineString.Points.First() : lane.LeftWay.LineString.Points.Last()
                }));
                // ボーダー再構築
                if (edgeInfo.Edge.isPrev ^ lane.IsReversed)
                    lane.SetBorder(RnLaneBorderType.Prev, newEdge);
                else
                    lane.SetBorder(RnLaneBorderType.Next, newEdge);
            }

            if (edgeInfo.LeftSideWalkEdge.SideWalk != null)
                ExtendSideWalk(edgeInfo.LeftSideWalkEdge, spline, scannedLineStrings, road, true, edgeInfo.Edge.isPrev);
            if (edgeInfo.RightSideWalkEdge.SideWalk != null)
                ExtendSideWalk(edgeInfo.RightSideWalkEdge, spline, scannedLineStrings, road, false, edgeInfo.Edge.isPrev);

            //foreach (var way in GetAllWaysAlongRoad(road, isPrev))
            //{
            //    //ExtendPointsAlongSpline(way.Item2.LineString.Points, spline, way.Item1 ^ isPrev);
            //}
        }

        private static void ExtendSideWalk(SideWalkEdgeInfo sideWalkEdgeInfo, Spline spline, HashSet<RnLineString> scannedLineStrings, RnRoad road, bool isLeft, bool isPrev)
        {
            var insideWay = sideWalkEdgeInfo.SideWalk.InsideWay;
            if (!scannedLineStrings.Contains(insideWay.LineString))
            {
                List<RnPoint> orderedLanePoints;
                if (isLeft)
                {
                    var laneWay = road.GetLeftWayOfLanes();
                    orderedLanePoints = new List<RnPoint>(laneWay.LineString.Points);
                    if (isPrev ^ road.MainLanes[0].IsReversed ^ laneWay.IsReversed)
                        orderedLanePoints.Reverse();
                    var index = orderedLanePoints.FindIndex(p => p.Vertex == (sideWalkEdgeInfo.IsInsidePrev ? sideWalkEdgeInfo.Edge.LineString.Points.First().Vertex : sideWalkEdgeInfo.Edge.LineString.Points.Last().Vertex));
                    for (; index < orderedLanePoints.Count && index >= 0; index++)
                    {
                        if (sideWalkEdgeInfo.IsInsidePrev)
                            insideWay.LineString.Points.Insert(0, orderedLanePoints[index]);
                        else
                            insideWay.LineString.Points.Add(orderedLanePoints[index]);
                    }
                }
                else
                {
                    var laneWay = road.GetRightWayOfLanes();
                    orderedLanePoints = new List<RnPoint>(laneWay.LineString.Points);
                    if (isPrev ^ road.MainLanes[road.MainLanes.Count - 1].IsReversed ^ laneWay.IsReversed)
                        orderedLanePoints.Reverse();
                    var index = orderedLanePoints.FindIndex(p => p.Vertex == (sideWalkEdgeInfo.IsInsidePrev ? sideWalkEdgeInfo.Edge.LineString.Points.First().Vertex : sideWalkEdgeInfo.Edge.LineString.Points.Last().Vertex));
                    for (; index < orderedLanePoints.Count && index >= 0; index++)
                    {
                        if (sideWalkEdgeInfo.IsInsidePrev)
                            insideWay.LineString.Points.Insert(0, orderedLanePoints[index]);
                        else
                            insideWay.LineString.Points.Add(orderedLanePoints[index]);
                    }
                }
                //ExtendPointsAlongSpline(insideWay.LineString.Points, spline, sideWalkEdgeInfo.IsInsidePrev);
                scannedLineStrings.Add(insideWay.LineString);
            }

            var outsideWay = sideWalkEdgeInfo.SideWalk.OutsideWay;
            if (!scannedLineStrings.Contains(outsideWay.LineString))
            {
                ExtendPointsAlongSpline(outsideWay.LineString.Points, spline, sideWalkEdgeInfo.IsOutsidePrev);
                scannedLineStrings.Add(outsideWay.LineString);
            }

            // エッジ再構築
            {
                var newEdge = new RnWay(new RnLineString(new List<RnPoint> {
                    sideWalkEdgeInfo.IsInsidePrev ? insideWay.LineString.Points.First() : insideWay.LineString.Points.Last(),
                    sideWalkEdgeInfo.IsOutsidePrev ? outsideWay.LineString.Points.First() : outsideWay.LineString.Points.Last()
                }));
                if (sideWalkEdgeInfo.IsStartEdge)
                    sideWalkEdgeInfo.SideWalk.SetStartEdgeWay(newEdge);
                else
                    sideWalkEdgeInfo.SideWalk.SetEndEdgeWay(newEdge);
            }
        }

        /// <summary>
        /// 交差点に道路を追加する
        /// </summary>
        /// <param name="edge"></param>
        /// <param name="spline"></param>
        /// <param name="addedRoad">足した道路のうち、交差点に併合されずに残ったもの</param>
        /// <returns>形の変わった交差点と、足した道路</returns>
        public static List<RnRoadBase> AddRoadAlongSpline(RnModel network, ExtensibleIntersectionEdge edge, Spline spline, out RnRoad addedRoad)
        {
            var edgeMaker = new RnIntersectionEdgeMaker(edge.intersection);
            var edgeInfo = edgeMaker.Execute(edge.neighbor, edge.index);

            // 長さ0の道路を生成
            var road = new RnRoad();
            RnWay leftmostWay = null, rightmostWay = null;
            RnSideWalk leftSideWalk = null, rightSideWalk = null;
            if (edgeInfo.LeftSideWalkEdge != null)
            {
                var startEdge = new RnWay(new RnLineString(edgeInfo.LeftSideWalkEdge.LineString.Points));
                startEdge.IsReversed = true;
                // 交差点の歩道エッジは時計回りのはず
                var outsideWay = new RnWay(new RnLineString(new List<RnPoint>() { edgeInfo.LeftSideWalkEdge.Points.First() }));
                var insideWay = new RnWay(new RnLineString(new List<RnPoint>() { edgeInfo.LeftSideWalkEdge.Points.Last() }));
                var sideWalk = RnSideWalk.Create(road, outsideWay, insideWay, startEdge, null);
                road.AddSideWalk(sideWalk);
                network.AddSideWalk(sideWalk);

                leftmostWay = insideWay;
                leftSideWalk = sideWalk;
            }
            if (edgeInfo.RightSideWalkEdge != null)
            {
                var startEdge = new RnWay(new RnLineString(edgeInfo.RightSideWalkEdge.LineString.Points));
                startEdge.IsReversed = true;
                // 交差点の歩道エッジは時計回りのはず
                var outsideWay = new RnWay(new RnLineString(new List<RnPoint>() { edgeInfo.RightSideWalkEdge.Points.Last() }));
                var insideWay = new RnWay(new RnLineString(new List<RnPoint>() { edgeInfo.RightSideWalkEdge.LineString.Points.First() }));
                var sideWalk = RnSideWalk.Create(road, outsideWay, insideWay, startEdge, null);
                road.AddSideWalk(sideWalk);
                network.AddSideWalk(sideWalk);

                rightmostWay = insideWay;
                rightSideWalk = sideWalk;
            }

            if (edgeInfo.Neighbor != null)
            {
                var leftWay = leftmostWay ?? new RnWay(new RnLineString(new List<RnPoint>() { edgeInfo.Neighbor.Border.Points.First() }));
                var rightWay = rightmostWay ?? new RnWay(new RnLineString(new List<RnPoint>() { edgeInfo.Neighbor.Border.Points.Last() }));
                var prevBorder = new RnWay(edgeInfo.Neighbor.Border.LineString);
                var lane = new RnLane(leftWay, rightWay, prevBorder, null);
                road.AddMainLane(lane);
                edgeInfo.Neighbor.Road = road;
                road.SetPrevNext(edge.intersection, null);
            }

            network.AddRoad(road);

            var roadGroup = road.CreateRoadGroup();

            var newEdgeInfo = new RoadEdgeInfo();
            newEdgeInfo.Edge = new ExtensibleRoadEdge(roadGroup, false, edge.center, edge.forward);

            if (leftSideWalk != null)
                newEdgeInfo.LeftSideWalkEdge = new SideWalkEdgeInfo
                {
                    IsInsidePrev = false,
                    IsOutsidePrev = false,
                    SideWalk = leftSideWalk,
                    Edge = leftSideWalk.EndEdgeWay,
                    IsStartEdge = false
                };

            if (rightSideWalk != null)
                newEdgeInfo.RightSideWalkEdge = new SideWalkEdgeInfo
                {
                    IsInsidePrev = false,
                    IsOutsidePrev = false,
                    SideWalk = rightSideWalk,
                    Edge = rightSideWalk.EndEdgeWay,
                    IsStartEdge = false
                };

            ExtendRoadAlongSpline(newEdgeInfo, spline);

            // 横断歩道を追加するために交差点を道路側に拡張
            var option = new RnModelEx.CalibrateIntersectionBorderOption();
            road.ParentModel.TrySliceRoadHorizontalNearByBorder(road, option, out var prevRoad, out var centerRoad, out var nextRoad);

            var result = prevRoad?.TryMerge2NeighborIntersection(RnLaneBorderType.Prev) ?? false;
            if (!result)
                Debug.LogWarning("Failed to merge 2 neighbor intersections");

            addedRoad = centerRoad;
            return new List<RnRoadBase>() { centerRoad.Prev, centerRoad };
        }

        /// <summary>
        /// Splineに沿ってLineStringの頂点を拡張する
        /// </summary>
        /// <param name="points"></param>
        /// <param name="spline"></param>
        /// <param name="isReversed">trueの場合末尾ではなく先頭から拡張する</param>
        private static void ExtendPointsAlongSpline(List<RnPoint> points, Spline spline, bool isReversed)
        {
            var startPoint = isReversed ? points.First() : points.Last();
            // スプラインからLineStringを生成する際のオフセット値を推定
            var offset = EstimateOffset(startPoint.Vertex, spline, 0f);

            var newPoints = ConvertSplineToLineStringPoints(spline, offset, false);
            newPoints.RemoveAt(0); // 先頭の点は重複するため削除

            // 新しい点を追加
            foreach (var point in newPoints)
            {
                if (isReversed)
                    points.Insert(0, new RnPoint(point));
                else
                    points.Add(new RnPoint(point));
            }

            //if (isReversed)
            //    newEdgePoint = points.First();
            //else
            //    newEdgePoint = points.Last();
        }

        private static float EstimateOffset(Vector3 point, Spline spline, float t)
        {
            var nearestPoint = GetNearestPointToSplineNormal(point, spline, t);
            // スプラインの法線方向を正としてオフセットを算出
            var tangent = spline.EvaluateTangent(t);
            Vector3 origin = spline.EvaluatePosition(t);
            var distance = Vector3.Distance(origin, nearestPoint);
            var normal = Vector3.Cross(tangent, Vector3.up).normalized;
            return Vector3.Dot(nearestPoint - origin, normal) > 0 ? distance : -distance;
        }

        /// <summary>
        /// pointから最も近いスプラインの法線直線上の点を取得
        /// </summary>
        /// <param name="point"></param>
        /// <param name="spline"></param>
        /// <param name="t"></param>
        /// <returns></returns>
        private static Vector3 GetNearestPointToSplineNormal(Vector3 point, Spline spline, float t)
        {
            var tangent = spline.EvaluateTangent(t);
            var normal = Vector3.Cross(tangent, Vector3.up).normalized;
            Vector3 origin = spline.EvaluatePosition(t);
            point.y = origin.y;
            return origin + normal * Vector3.Dot(point - origin, normal);
        }

        /// <summary>
        /// SplineをLineStringに変換する。
        /// </summary>
        private static List<Vector3> ConvertSplineToLineStringPoints(Spline spline, float offset, bool isReversed, float distanceThreshold = 30f, float angleThreshold = 5f)
        {
            var destPoints = new List<Vector3>();

            // 始点に頂点を追加
            float t = isReversed ? 1f : 0f;
            Vector3 prevPoint = spline.EvaluatePosition(t);
            Vector3 prevTangent = spline.EvaluateTangent(t);
            destPoints.Add(GetOffsetPointToNormalDirection(prevPoint, prevTangent, offset));

            while (isReversed ? t > 0f : t < 1f)
            {
                // 1m毎にスプライン上の点を取ってきて、distanceThreshold以上離れているかangleThreshold以上角度が異なる場合に頂点として追加
                spline.GetPointAtLinearDistance(t, isReversed ? -1f : 1f, out float newT);
                var newPoint = spline.EvaluatePosition(newT);
                var newTangent = spline.EvaluateTangent(newT);

                if (Vector3.Distance(prevPoint, newPoint) > distanceThreshold || Vector3.Angle(prevTangent, newTangent) > angleThreshold)
                {
                    destPoints.Add(GetOffsetPointToNormalDirection(newPoint, newTangent, offset));
                    prevPoint = newPoint;
                    prevTangent = newTangent;
                }

                t = newT;

                if (isReversed ? t <= 0f : t >= 1f)
                {
                    // 終点に頂点を追加
                    var lastPoint = GetOffsetPointToNormalDirection(
                        spline.EvaluatePosition(isReversed ? 0f : 1f),
                        spline.EvaluateTangent(isReversed ? 0f : 1f),
                        offset);

                    // 頂点重複を避けるため、最後の点と前回の点が近い場合は最後の点を削除
                    if (Vector3.Distance(lastPoint, prevPoint) <= 1f)
                    {
                        destPoints.RemoveAt(destPoints.Count - 1);
                    }

                    destPoints.Add(lastPoint);
                }
            }

            return destPoints;
        }

        private static Vector3 GetOffsetPointToNormalDirection(Vector3 point, Vector3 tangent, float offset)
        {
            var normal = Vector3.Cross(tangent, Vector3.up).normalized;
            return point + normal * offset;
        }
    }
}
