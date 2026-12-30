using PLATEAU.RoadNetwork.Structure;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PLATEAU.RoadNetwork.AddSystem
{
    internal class RnSideWalkEdgeAligner : RnRoadEdgeMakerBase<RnSideWalk>
    {
        /// <summary> 端での歩道の幅が分からないときに、延ばす歩道の幅（m） </summary>
        private const float DefaultSideWalkWidth = 3f;

        Vector3 oldEdgeDirection;
        Vector3 oldEdgeCenter;
        Vector3 newEdgeDirection;
        Vector3 newEdgeCenter;

        // Cache
        Dictionary<RnLineString, (RnPoint oldEdgePoint, RnPoint newEdgePoint)> scannedLineStrings;
        RnRoad road;
        RnSideWalk target;
        bool isRoadPrev;
        bool isLeftSideWalk;
        bool isInsidePrev;
        bool isOutsidePrev;
        bool isStartEdge;
        List<RnPoint> oldEdgePoints;
        List<RnPoint> newEdgePoints;

        public RnSideWalkEdgeAligner(Vector3 oldEdgeCenter, Vector3 oldEdgeDirection, Vector3 newEdgeCenter, Vector3 newEdgeDirection)
        {
            this.oldEdgeDirection = oldEdgeDirection;
            this.oldEdgeCenter = oldEdgeCenter;
            this.newEdgeDirection = newEdgeDirection;
            this.newEdgeCenter = newEdgeCenter;
        }

        public void Execute(RnRoad road, RnSideWalk target, Dictionary<RnLineString, (RnPoint oldEdgePoint, RnPoint newEdgePoint)> scannedLineStrings, bool isInsidePrev, bool isOutsidePrev, bool isStartEdge, bool isLeftSideWalk, bool isRoadPrev)
        {
            this.road = road;
            this.isRoadPrev = isRoadPrev;
            this.target = target;
            this.scannedLineStrings = scannedLineStrings;
            this.isLeftSideWalk = isLeftSideWalk;
            this.isInsidePrev = isInsidePrev;
            this.isOutsidePrev = isOutsidePrev;
            this.isStartEdge = isStartEdge;
            this.oldEdgePoints = new List<RnPoint>();
            this.newEdgePoints = new List<RnPoint>();

            AlignSideWalk();
        }

        private void AlignSideWalk()
        {
            if (target == null)
                return;

            AlignWay(target.InsideWay, isInsidePrev, true);
            AlignWay(target.OutsideWay, isOutsidePrev, false);

            if (oldEdgePoints.Count == 0 || newEdgePoints.Count == 0)
            {
                Debug.LogWarning($"old edge count: {oldEdgePoints.Count}, new edge count: {newEdgePoints.Count}");
                return;
            }

            // エッジ再構築
            if (isStartEdge)
                target.SetStartEdgeWay(new RnWay(new RnLineString(newEdgePoints)));
            else
                target.SetEndEdgeWay(new RnWay(new RnLineString(newEdgePoints)));
        }

        private void AlignWay(RnWay way, bool isPrev, bool isInside)
        {
            RnPoint oldEdgePoint = null;
            RnPoint newEdgePoint = null;
            if (!scannedLineStrings.ContainsKey(way.LineString))
            {
                var runsFarAlongEdge = AlignWayEdge(way.LineString.Points, oldEdgeCenter, oldEdgeDirection, newEdgeCenter, newEdgeDirection, out oldEdgePoint, out newEdgePoint, isPrev);

                if (isInside)
                {
                    RnWay laneEdgeWay;
                    RnPoint edgePoint;

                    if (isLeftSideWalk)
                    {
                        laneEdgeWay = road.GetLeftWayOfLanes();
                        edgePoint = (isRoadPrev ^ road.MainLanes.First().IsReversed ^ laneEdgeWay.IsReversed) ? laneEdgeWay.LineString.Points.First() : laneEdgeWay.LineString.Points.Last();
                    }
                    else
                    {
                        laneEdgeWay = road.GetRightWayOfLanes();
                        edgePoint = (isRoadPrev ^ road.MainLanes.Last().IsReversed ^ laneEdgeWay.IsReversed) ? laneEdgeWay.LineString.Points.First() : laneEdgeWay.LineString.Points.Last();
                    }

                    // Laneの頂点と共有化
                    if (isPrev)
                    {
                        way.LineString.Points.RemoveAt(0);
                        way.LineString.Points.Insert(0, edgePoint);
                    }
                    else
                    {
                        way.LineString.Points.RemoveAt(way.LineString.Points.Count - 1);
                        way.LineString.Points.Add(edgePoint);
                    }
                    newEdgePoint = edgePoint;
                }
                else if (runsFarAlongEdge && newEdgePoints.Count > 0)
                {
                    // 外側の線が端の辺に沿って遠くまで続くと、端での歩道の幅が線からは決まらず、車道に重なるか幅がなくなる
                    var inside = newEdgePoints.Last().Vertex;
                    var outward = Vector3.Dot(inside - newEdgeCenter, newEdgeDirection) < 0f ? -newEdgeDirection.normalized : newEdgeDirection.normalized;
                    newEdgePoint.Vertex = inside + outward * DefaultSideWalkWidth;
                }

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
    }
}
