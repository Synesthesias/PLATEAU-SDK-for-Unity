using PLATEAU.RoadNetwork.Structure;
using System.Collections.Generic;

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
        /// 交差点を置いたあとに、スケルトンを作り直す
        /// </summary>
        public void RefreshAfterIntersectionAdded(RnIntersection intersection, RnRoad removedRoad)
        {
            SkeletonData.ReconstructIncludeNeighbors(intersection);
            SkeletonData.Roads.RemoveAll(s => s.Road == removedRoad);
        }
    }
}
