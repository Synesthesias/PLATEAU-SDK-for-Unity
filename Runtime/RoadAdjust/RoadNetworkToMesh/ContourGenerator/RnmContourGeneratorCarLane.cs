using PLATEAU.RoadNetwork;
using PLATEAU.RoadNetwork.Structure;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PLATEAU.RoadAdjust.RoadNetworkToMesh
{
    /// <summary>
    /// 車道の輪郭線を生成します。レーンは分割します。
    /// </summary>
    internal class RnmContourGeneratorCarLane : IRnmContourGenerator
    {
        /// <summary> 片方の端しか歩道のエッジに接していない線でも、車道として塗る長さの上限（m）。短ければ、直線で閉じても塗りすぎは小さい。 </summary>
        private const float MaxOneEndTouchingLength = 15f;

        public RnmContourMeshList Generate(IRrTarget target)
        {
            var contourMeshList = new RnmContourMeshList();
            foreach (var road in target.Roads())
            {
                var contours = GenerateCarLane(road);
                var targetObjs = new[]{new RoadReproduceSource(road)};
                var contourMeshes = new RnmContourMeshList
                (
                    contours.Select(c => new RnmContourMesh(targetObjs, c))
                );
                contourMeshList.AddRange(contourMeshes);
            }

            return contourMeshList;
        }

        public IEnumerable<RnmContour> GenerateCarLane(RnRoad road)
        {
            // 車道
            var allLanesWithMedian = road.AllLanesWithMedian.ToArray();
            var allLanesCount = allLanesWithMedian.Length;
            for (int i = 0; i < allLanesCount; i++)
            {
                var lane = allLanesWithMedian[i];
                if (lane == road.MedianLane) continue; // MedianLaneは別で処理します
                
                // 輪郭線となる線を集めていきます
                var contourCalc = new RnmContourCalculator(RnmMaterialType.RoadCarLane);
                
                var nextBorder = lane.GetBorder(RnLaneBorderType.Next);
                var prevBorder = lane.GetBorder(RnLaneBorderType.Prev);
                var uv1Calc = new RnmLaneUV1Calc(lane, allLanesCount, i, nextBorder, prevBorder);
                
                // Next側の境界を追加します。
                if (nextBorder != null)
                {
                    contourCalc.AddLine(nextBorder, uv1Calc.NextBorderStart(), uv1Calc.NextBorderEnd());
                }
                
                // Prev側の境界を追加します。
                if (prevBorder != null)
                {
                    contourCalc.AddLine(prevBorder, uv1Calc.PrevBorderStart(), uv1Calc.PrevBorderEnd());
                }
                
                // 右側の境界を追加します。
                var rightWay = lane.RightWay;
                if (rightWay != null)
                {
                    contourCalc.AddLine(rightWay, uv1Calc.RightWayStart(), uv1Calc.RightWayEnd());
                }
                
                // 左側の境界を追加します。
                var leftWay = lane.LeftWay;
                if (leftWay != null)
                {
                    contourCalc.AddLine(leftWay, uv1Calc.LeftWayStart(), uv1Calc.LeftWayEnd());
                }

                yield return contourCalc.Calculate();
            }

            // MainLanesの外にあるが、歩道に隣接していない部分
            var left = road.GetMergedSideWay(RnDir.Left);
            var right = road.GetMergedSideWay(RnDir.Right);
            var sides = new List<IEnumerable<Vector3>> { left, right }.Where(s => s != null);
            var walks = road.SideWalks.Where(s => s != null).ToArray();
            var selfSideEdges = road.SideWalks
                .SelectMany(s => s.EdgeWays);
            var neighborSideEdges = road
                .GetNeighborRoads()
                .SelectMany(r => r.SideWalks)
                .SelectMany(s => s.EdgeWays);
            var sideEdges = neighborSideEdges.Concat(selfSideEdges).ToArray();
            foreach (var side in sides)
            {
                if (walks.Any(w => w.OutsideWay != null && AreTouching(side, w.OutsideWay))) continue;
                if (walks.Any(w => w.InsideWay != null && AreTouching(side, w.InsideWay))) continue;
                var touchingEdges = sideEdges.Where(e => AreTouching(side, e)).ToArray();
                if (touchingEdges.Length == 0) continue;
                // 片方の端しか歩道のエッジに接していないと、もう片方の端まで直線で閉じることになり、道路が曲がっているとカーブの内側を塗ってしまう。
                // 短い線まで除くと、隣の道路との間に穴が残る。
                var bothEndsTouch = IsTouchingAnyOf(side.First(), touchingEdges) && IsTouchingAnyOf(side.Last(), touchingEdges);
                if (!bothEndsTouch && Length(side) > MaxOneEndTouchingLength) continue;
                // 両端が接していても、端どうしは直線で閉じるので、輪を描くような道路では輪の内側を塗ってしまう。
                if (DistanceFromChord(side) > touchingEdges.Max(Length)) continue;
                var calc = new RnmContourCalculator(RnmMaterialType.RoadCarLane);
                calc.AddLine(side, Vector2.zero, Vector2.zero); // FIXME UV1は未実装
                foreach (var touchingEdge in touchingEdges)
                {
                    calc.AddLine(touchingEdge, Vector2.zero, Vector2.zero); // FIXME UV1は未実装
                }
                yield return calc.Calculate();
            }
            
        }

        /// <summary> 線が、両端を結ぶ直線から最も離れる距離 </summary>
        private static float DistanceFromChord(IEnumerable<Vector3> line)
        {
            var points = line.ToArray();
            var chord = points[^1] - points[0];
            return points.Max(p => (p - points[0] - Mathf.Clamp01(Vector3.Dot(p - points[0], chord) / Mathf.Max(chord.sqrMagnitude, 1e-6f)) * chord).magnitude);
        }

        private static float Length(IEnumerable<Vector3> line)
        {
            var points = line.ToArray();
            return points.Zip(points.Skip(1), Vector3.Distance).Sum();
        }

        private bool IsTouchingAnyOf(Vector3 point, IEnumerable<IEnumerable<Vector3>> lines)
        {
            return lines.Any(line => AreTouching(new[] { point }, line));
        }

        private bool AreTouching(IEnumerable<Vector3> a, IEnumerable<Vector3> bArg)
        {
            var b = bArg.ToArray();
            return a.Any(p => b.Any(p2 => Vector3.Distance(p, p2) < 1f));
        }
    }
}