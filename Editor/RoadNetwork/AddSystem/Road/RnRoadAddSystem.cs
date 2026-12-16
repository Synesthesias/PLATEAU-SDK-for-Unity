using PLATEAU.Editor.RoadNetwork.AddSystem;
using PLATEAU.RoadNetwork.AddSystem;
using PLATEAU.RoadNetwork.Structure;
using System;
using System.Collections.Generic;
using UnityEngine.Splines;

namespace PLATEAU.Editor.RoadNetwork.EditingSystemSubMod
{
    internal class RnRoadAddSystem : RnSplineSystemBase, ICreatedSplineReceiver
    {
        public bool IsActive { get; private set; } = false;

        /// <summary>
        /// 道路追加後のアクション
        /// </summary>
        public Action<List<RnRoadBase>> OnRoadAdded { get; set; }

        private SplineCreateHandles splineCreateHandles;

        private RnSkeletonHandles extensiblePointHandles;

        private RoadNetworkAddSystemContext context;

        private ExtensibleIntersectionEdge selectedIntersection;
        private ExtensibleRoadEdge selectedRoad;
        private bool isRoadSelected = false;

        public RnRoadAddSystem(RoadNetworkAddSystemContext context)
        {
            this.context = context;
            splineCreateHandles = new SplineCreateHandles(splineEditorCore, this);
            extensiblePointHandles = new RnSkeletonHandles(context);
            extensiblePointHandles.OnRoadSelected = (edge) =>
            {
                selectedRoad = edge;
                isRoadSelected = true;

                // スプラインの終点候補の設定
                //var endPoints = new List<SplineEndPoint>();
                //foreach (var intersectionSkeleton in context.SkeletonData.Intersections)
                //{
                //    intersectionSkeleton.ExtensibleEdges.ForEach(e =>
                //    {
                //        endPoints.Add(new SplineEndPoint
                //        {
                //            position = e.center,
                //            tangent = -e.forward
                //        });
                //    });
                //}

                //splineCreateHandles.SetEndPoints(endPoints);

                // 作図開始
                splineCreateHandles.BeginCreateSpline(edge.center, edge.forward);
            };
            extensiblePointHandles.OnIntersectionSelected = (edge) =>
            {
                selectedIntersection = edge;
                isRoadSelected = false;

                // スプラインの終点候補の設定(始点は外す)
                //var endPoints = new List<SplineEndPoint>();
                //foreach (var intersectionSkeleton in context.SkeletonData.Intersections)
                //{
                //    intersectionSkeleton.ExtensibleEdges.ForEach(e =>
                //    {
                //        if (e.intersection == edge.intersection)
                //            return;

                //        endPoints.Add(new SplineEndPoint
                //        {
                //            position = e.center,
                //            tangent = -e.forward
                //        });
                //    });
                //}

                //splineCreateHandles.SetEndPoints(endPoints);

                // 作図開始
                splineCreateHandles.BeginCreateSpline(edge.center, edge.forward);
            };
        }

        public void Activate()
        {
            IsActive = true;
            splineCreateHandles = new SplineCreateHandles(splineEditorCore, this);
        }

        public void Deactivate()
        {
            IsActive = false;
            splineEditorCore.Reset();
            splineCreateHandles = null;
        }

        public override void HandleSceneGUI(UnityEngine.Object target)
        {
            if (!IsActive)
                return;

            // 1. 頂点をSphereで描画＆クリックしたらスプライン作図開始
            if (!splineCreateHandles.IsCreatingSpline)
                extensiblePointHandles.HandleSceneGUI(target, true, true);

            // 2. SplineCreateHandles でノット追加＆移動を処理
            splineCreateHandles.HandleSceneGUI();
        }

        /// <summary>
        /// スプライン作図が完了したタイミングで呼ばれる
        /// → クリック時に記憶しておいた `selectedRoad` を用いて、
        ///    その道路をスプラインに反映する
        /// </summary>
        public void OnSplineCreated(Spline spline)
        {
            var dirtyObjects = new List<RnRoadBase>();
            if (isRoadSelected)
            {
                dirtyObjects.Add(RnRoadAdder.ExtendRoad(selectedRoad, spline));
            }
            else
            {
                dirtyObjects = RnRoadAdder.AddRoadAlongSpline(context.RoadNetwork, selectedIntersection, spline, out _);
            }
            splineEditorCore.Reset();
            OnRoadAdded?.Invoke(dirtyObjects);
        }

        public void OnSplineCreatCanceled()
        {
            splineEditorCore.Reset();
        }
    }
}