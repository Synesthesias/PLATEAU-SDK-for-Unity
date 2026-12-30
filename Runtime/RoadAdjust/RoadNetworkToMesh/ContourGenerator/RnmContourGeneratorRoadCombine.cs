using System.Linq;

namespace PLATEAU.RoadAdjust.RoadNetworkToMesh
{
    /// <summary> 道路の輪郭線を生成します。道路レーンはまとめます。 </summary>
    internal class RnmContourGeneratorRoadCombine : IRnmContourGenerator
    {

        public RnmContourMeshList Generate(IRrTarget target)
        {
            var cMeshes = new RnmContourMeshList();
            // 道路ごとに輪郭を追加します。
            foreach (var road in target.Roads())
            {
                var targetObjs = new []{new RoadReproduceSource(road)};

                var carLanes = new RnmContourGeneratorCarLane().GenerateCarLane(road).ToArray();
                var sideWalks = new RnmContourGeneratorSidewalk().GenerateSidewalks(road).ToArray();
                // 道路が一周して自分と重なると、あとに描く歩道が車道を隠すため、歩道の方を除きます。
                foreach (var sideWalk in sideWalks) sideWalk.CutBy = carLanes;
                var medianLanes = new RnmContourGeneratorMedianLane().GenerateMedianLane(road);
                var cMesh = new RnmContourMesh(targetObjs, carLanes.Concat(sideWalks).Concat(medianLanes));
                cMeshes.Add(cMesh);
            }

            return cMeshes;            
        }
        
    }
}