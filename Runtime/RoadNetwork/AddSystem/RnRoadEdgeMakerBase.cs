using PLATEAU.RoadNetwork.Structure;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PLATEAU.RoadNetwork.AddSystem
{
    /// <summary>
    /// 新しく道路・交差点を接続するためのエッジを作成するクラス
    /// TODO: 継承クラスにおいて各Wayの向きを無理やり推定しているが、そもそもデータ仕様として向きを統一するべきか検討
    /// </summary>
    public abstract class RnRoadEdgeMakerBase<RnRoadBase>
    {
        /// <summary> 旧エッジ上の点をエッジの一部とみなす、線の端からの距離の下限（m）。道路の幅がこれより広いときは、道路の幅まで </summary>
        private const float MinEdgeReach = 8f;

        /// <summary> 端の点を取り替えると横に大きくずれるとみなす、旧エッジの長さに対する割合 </summary>
        private const float LargeShiftRatio = 0.5f;

        /// <summary> 新しいエッジの上でも道路の幅が保たれるとみなす、旧エッジの長さに対する割合 </summary>
        private const float KeptWidthRatio = 0.7f;

        /// <summary> 車線 1 本の幅に満たない旧エッジは、端の点が道路の幅を表していないとみなす（m） </summary>
        private const float MinReliableEdgeLength = 2f;

        protected static RnWay GetOrCreateSideWalkEdge(RnSideWalk sideWalk, Vector3 edgeLineOrigin, Vector3 edgeLineDirection, out bool isStartEdge)
        {
            isStartEdge = false;
            var points = sideWalk.OutsideWay.LineString.Points;
            var shouldCreateEdgeToPrev = false;
            // pointsの終点側でエッジ上に存在する点群を取得
            var pointsOnEdge = new List<RnPoint>();
            foreach (var point in new Stack<RnPoint>(points))
            {
                if (GetDistanceToLine(point, edgeLineOrigin, edgeLineDirection) < 1f)
                {
                    pointsOnEdge.Add(point);
                }
                else
                    break;
            }

            // エッジ上の点がない場合は始点側をチェック
            if (pointsOnEdge.Count == 0)
            {
                foreach (var point in points)
                {
                    if (GetDistanceToLine(point, edgeLineOrigin, edgeLineDirection) < 1f)
                    {
                        pointsOnEdge.Add(point);
                    }
                    else
                        break;
                }
                shouldCreateEdgeToPrev = true;
            }

            if (pointsOnEdge.Count == 0)
            {
                return null;
            }

            // エッジ上の最後の点以外pointsから削除
            foreach (var point in pointsOnEdge.GetRange(0, pointsOnEdge.Count - 1))
            {
                points.Remove(point);
            }
            if (!shouldCreateEdgeToPrev)
            {
                pointsOnEdge.Reverse();
            }

            if (sideWalk.StartEdgeWay == null || sideWalk.StartEdgeWay.LineString.Points.Contains(pointsOnEdge.First()))
            {
                isStartEdge = true;
                if (sideWalk.StartEdgeWay == null)
                {
                    sideWalk.SetStartEdgeWay(new RnWay(new RnLineString(pointsOnEdge)));
                }
                else
                {
                    sideWalk.StartEdgeWay.LineString.Points.AddRange(pointsOnEdge.Skip(1));
                }
                return sideWalk.StartEdgeWay;
            }
            else
            {
                if (sideWalk.EndEdgeWay == null || sideWalk.EndEdgeWay.LineString.Points.Contains(pointsOnEdge.First()))
                {
                    if (sideWalk.EndEdgeWay == null)
                    {
                        sideWalk.SetEndEdgeWay(new RnWay(new RnLineString(pointsOnEdge)));
                    }
                    else
                    {
                        sideWalk.EndEdgeWay.LineString.Points.AddRange(pointsOnEdge.Skip(1));
                    }
                    return sideWalk.EndEdgeWay;
                }
            }
            return null;
        }

        protected static float GetDistanceToLine(Vector3 point, Vector3 origin, Vector3 direction)
        {
            float t = Vector3.Dot(point - origin, direction) / direction.sqrMagnitude;
            Vector3 closest = origin + t * direction;
            return Vector3.Distance(point, closest);
        }

        /// <summary>
        /// Pointsの端点をnewEdgeに合わせる
        /// </summary>
        /// <param name="points"></param>
        /// <param name="oldEdgeCenter"></param>
        /// <param name="oldEdgeDirection"></param>
        /// <param name="newEdgeCenter"></param>
        /// <param name="newEdgeDirection"></param>
        /// <param name="oldEdgePoint"></param>
        /// <param name="newEdgePoint"></param>
        /// <param name="isPrev"></param>
        /// <returns>線が旧エッジの延長に沿って、端から離れた所まで続いていればtrue</returns>
        protected bool AlignWayEdge(List<RnPoint> points, Vector3 oldEdgeCenter, Vector3 oldEdgeDirection, Vector3 newEdgeCenter, Vector3 newEdgeDirection, out RnPoint oldEdgePoint, out RnPoint newEdgePoint, bool isPrev = false)
        {
            var runsFarAlongEdge = false;

            // isPrevの場合は先頭側を処理する
            if (isPrev)
                points.Reverse();

            oldEdgePoint = points.Last();

            // 1. 旧エッジに沿った点が複数ある場合はそれらを削除する。（歩道のOutsideが中心線に対して直角に閉じている場合があるため）
            // pointsのエッジ上に存在する点群を取得。エッジの延長に沿って遠くまで続く線では、端から離れた点は道路の側線なので含めない
            var edgeReach = Mathf.Max(oldEdgeDirection.magnitude, MinEdgeReach);
            var pointsOnEdge = new List<RnPoint>();
            foreach (var point in new Stack<RnPoint>(points))
            {
                if (GetHorizontalDistanceToLine(point, oldEdgeCenter, oldEdgeDirection) >= 1f)
                    break;
                if (Vector3.Distance(point, oldEdgePoint) > edgeReach)
                {
                    runsFarAlongEdge = true;
                    break;
                }
                pointsOnEdge.Add(point);
            }
            // エッジ上の最初の点以外pointsから削除
            if (pointsOnEdge.Count > 1)
            {
                foreach (var point in pointsOnEdge)
                {
                    points.Remove(point);
                }
                points.Add(pointsOnEdge.Last());
            }

            var lastPoint = points.Last();
            points.Remove(lastPoint);

            // 2. 新しいエッジに終点が来るように調整
            var distanceWithSign = GetDistanceToLineWithSign(lastPoint.Vertex, newEdgeDirection, newEdgeCenter, newEdgeDirection);
            if (distanceWithSign < 0f)
            {
                // 伸ばす必要があるケース
                points.Add(new RnPoint(ProjectToLine(lastPoint.Vertex, newEdgeCenter, newEdgeDirection)));
            }
            else
            {
                // 縮める必要があるケース
                // TODO: LineStringの頂点を削除する処理を追加
                var projectedLast = ProjectToLine(lastPoint.Vertex, newEdgeCenter, newEdgeDirection);
                var projectedPrevious = ProjectToLine(points.Last().Vertex, newEdgeCenter, newEdgeDirection);
                // 1つ手前の点が道路の横へ離れていると、線が大きくずれて路面が崩れるため、端の点の位置を使う
                var useLast = Vector3.Distance(projectedLast, projectedPrevious) > oldEdgeDirection.magnitude * LargeShiftRatio
                              && KeepsWidth(oldEdgeDirection, newEdgeDirection);
                points.Add(new RnPoint(useLast ? projectedLast : projectedPrevious));
            }

            newEdgePoint = points.Last();

            if (isPrev)
                points.Reverse();

            return runsFarAlongEdge;
        }

        /// <summary> 歩道の外側の線は、縁石や法面で車道と高さが違うことがあるため、高さを除いて測る </summary>
        private static float GetHorizontalDistanceToLine(Vector3 point, Vector3 origin, Vector3 direction)
        {
            point.y = origin.y;
            direction.y = 0f;
            return GetDistanceToLine(point, origin, direction);
        }

        /// <summary>
        /// 旧エッジの両端を新しいエッジに投影しても、道路の幅が保たれるか。
        /// 旧エッジが道路に対して斜めだと、投影した両端の間が狭くなり、道路が細くなる。
        /// </summary>
        private static bool KeepsWidth(Vector3 oldEdgeDirection, Vector3 newEdgeDirection)
        {
            var oldWidth = oldEdgeDirection.magnitude;
            return oldWidth > MinReliableEdgeLength
                   && Mathf.Abs(Vector3.Dot(oldEdgeDirection, newEdgeDirection.normalized)) > oldWidth * KeptWidthRatio;
        }

        protected static Vector3 ProjectToLine(Vector3 point, Vector3 lineOrigin, Vector3 lineDirection)
        {
            var v = point - lineOrigin;
            var t = Vector3.Dot(v, lineDirection) / Vector3.Dot(lineDirection, lineDirection);
            return lineOrigin + t * lineDirection;
        }

        protected static float GetDistanceToLineWithSign(Vector3 point, Vector3 forward, Vector3 lineOrigin, Vector3 lineDirection)
        {
            var projected = ProjectToLine(point, lineOrigin, lineDirection);
            var v = projected - point;
            return Vector3.Dot(v, forward) < 0f ? -v.magnitude : v.magnitude;
        }
    }
}
