using PLATEAU.RoadNetwork.Structure;
using System;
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

        /// <summary> 計算の誤差で越えただけの点は、新しいエッジの上にあるとみなす（m） </summary>
        private const float OnNewEdgeThreshold = 0.01f;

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
            points.Add(new RnPoint(FitToNewEdge(points, lastPoint.Vertex, newEdgeCenter, newEdgeDirection, edgeReach)));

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
        /// 線の終点を新しいエッジの上に置く位置を求める。
        /// 終点が新しいエッジに届いていなければ延ばし、越えていれば、線が新しいエッジを横切る所で切る。
        /// 越えた部分にある途中の点は、折り返しを防ぐためpointsから削除する。
        /// </summary>
        /// <param name="points">終点を除いた線</param>
        private static Vector3 FitToNewEdge(List<RnPoint> points, Vector3 last, Vector3 newEdgeCenter, Vector3 newEdgeDirection, float maxTrim)
        {
            // newEdgeDirectionは道路の延びる向きと上方向の外積なので、逆に掛けると延びる向きに戻る
            var forward = Vector3.Cross(Vector3.up, newEdgeDirection).normalized;
            float DistanceBeyondEdge(Vector3 point) => Vector3.Dot(point - newEdgeCenter, forward);

            var beyond = last;
            while (DistanceBeyondEdge(beyond) > OnNewEdgeThreshold)
            {
                if (points.Count == 0)
                    throw new InvalidOperationException("線に端の点しかないため、道路の端の形を決められません。");

                var previous = points.Last().Vertex;
                var from = DistanceBeyondEdge(previous);
                if (from <= 0f)
                    return ProjectToLine(Vector3.Lerp(previous, beyond, from / (from - DistanceBeyondEdge(beyond))), newEdgeCenter, newEdgeDirection);

                if (points.Count == 1 || Vector3.Distance(previous, last) > maxTrim)
                    break;
                beyond = previous;
                points.RemoveAt(points.Count - 1);
            }

            return ProjectToLine(beyond, newEdgeCenter, newEdgeDirection);
        }

        protected static Vector3 ProjectToLine(Vector3 point, Vector3 lineOrigin, Vector3 lineDirection)
        {
            var v = point - lineOrigin;
            var t = Vector3.Dot(v, lineDirection) / Vector3.Dot(lineDirection, lineDirection);
            return lineOrigin + t * lineDirection;
        }
    }
}
