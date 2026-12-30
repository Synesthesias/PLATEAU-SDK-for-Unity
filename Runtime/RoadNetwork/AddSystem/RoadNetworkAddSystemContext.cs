using PLATEAU.RoadNetwork.Structure;
using System.Collections.Generic;
using System.Linq;

namespace PLATEAU.RoadNetwork.AddSystem
{
    internal class RoadNetworkAddSystemContext
    {
        public RnModel RoadNetwork { get; private set; }
        public RoadNetworkSkeletonData SkeletonData { get; private set; }

        public RoadNetworkAddSystemContext(RnModel roadNetwork)
        {
            SkeletonData = new RoadNetworkSkeletonData(roadNetwork);
            RoadNetwork = roadNetwork;
        }

        /// <summary>
        /// 道路を延ばした・足したあとに、交差点のトラックとスケルトンを作り直す
        /// </summary>
        public void RefreshAfterRoadAdded(IEnumerable<RnRoadBase> dirtyObjects)
        {
            foreach (var obj in dirtyObjects)
            {
                if (obj is RnIntersection intersection)
                {
                    intersection.BuildTracks();
                }

                SkeletonData.ReconstructIncludeNeighbors(obj);
            }
        }

        /// <summary>
        /// 交差点を置いたあとに、交差点のトラックとスケルトンを作り直す
        /// </summary>
        public void RefreshAfterIntersectionAdded(RnIntersection intersection, RnRoad slicedRoad)
        {
            // 道路が短くて切り分けられないと併合が走らず、トラックが作られないため
            intersection.BuildTracks();
            SkeletonData.ReconstructIncludeNeighbors(intersection);
            // 切り分けた元の道路は、交差点の手前の道路として残ることがある
            if (!RoadNetwork.Roads.Contains(slicedRoad))
                SkeletonData.Roads.RemoveAll(s => s.Road == slicedRoad);
        }
    }
}
