using PLATEAU.RoadNetwork.AddSystem;
using PLATEAU.RoadNetwork.Structure;
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PLATEAU.Editor.RoadNetwork.AddSystem
{
    /// <summary>
    /// 交差点タイプ
    /// </summary>
    enum IntersectionType
    {
        T = 0,
        Cross = 1,
    }

    internal class IntersectionAddSystem
    {
        public bool IsActive { get; private set; } = false;
        public IntersectionType IntersectionType { get; private set; } = IntersectionType.Cross;
        public bool IsCreating { get; private set; } = false;

        private RoadEdgeInfo selectedEdgeInfo;
        private TIntersectionType tIntersectionType = TIntersectionType.Front;

        /// <summary>
        /// 交差点形状 (T字路ならば切り欠き方向を指定)
        /// </summary>
        private TIntersectionType SelectedTIntersectionType => IntersectionType == IntersectionType.Cross
            ? TIntersectionType.None
            : tIntersectionType;

        /// <summary>
        /// 交差点追加後のアクション (交差点と、交差点に接続する道路のペアを返す)
        /// </summary>
        public Action<RnIntersection, RnRoad> OnIntersectionAdded { get; set; }

        private RnSkeletonHandles roadSelectionHandles;
        private RoadNetworkAddSystemContext context;

        public IntersectionAddSystem(RoadNetworkAddSystemContext context)
        {
            this.context = context;
            this.roadSelectionHandles = new RnSkeletonHandles(context);
            this.roadSelectionHandles.OnRoadSelected += HandlePointPicked;
        }

        /// <summary>
        /// 交差点追加モードを有効化
        /// </summary>
        public void Activate()
        {
            IsActive = true;
        }

        /// <summary>
        /// 交差点追加モードを無効化
        /// </summary>
        public void Deactivate()
        {
            IsActive = false;
            IsCreating = false;
        }

        /// <summary>
        /// SceneView上でのGUIハンドリング
        /// </summary>
        public void HandleSceneGUI(SceneView sceneView)
        {
            if (!IsActive) return;

            // まだ道路を選択していない場合は、ハンドルで選択処理
            if (!IsCreating)
            {
                roadSelectionHandles.HandleSceneGUI(sceneView, true, false);
                return;
            }

            // RキーでT字路の切り欠き方向をローテーション
            if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.R)
            {
                RotateTIntersectionType();
            }
            // エンターキーで交差点を確定
            if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Return)
            {
                AddIntersection();
                IsCreating = false;
            }
            // Escキーでキャンセル
            else if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)
            {
                IsCreating = false;
            }

            // プレビューを描画
            DrawPreviewExterior();
        }

        /// <summary>
        /// T字路の切り欠き方向を順番に切り替える
        /// </summary>
        private void RotateTIntersectionType()
        {
            switch (tIntersectionType)
            {
                case TIntersectionType.Left:
                    tIntersectionType = TIntersectionType.Right;
                    break;
                case TIntersectionType.Right:
                    tIntersectionType = TIntersectionType.Front;
                    break;
                case TIntersectionType.Front:
                    tIntersectionType = TIntersectionType.Left;
                    break;
            }
        }

        /// <summary>
        /// 選択された道路エッジから情報を取得して交差点作成モードに入る
        /// </summary>
        private void HandlePointPicked(ExtensibleRoadEdge edge)
        {
            if (edge.road == null) return;

            var edgeMaker = new RnRoadEdgeMaker(edge.road.Roads[0]);
            selectedEdgeInfo = edgeMaker.Execute(edge);
            IsCreating = true;
        }

        /// <summary>
        /// 交差点プレビューを描画
        /// </summary>
        private void DrawPreviewExterior()
        {
            var data = RnIntersectionAdder.CreateIntersectionGeometryData(selectedEdgeInfo);

            // 外枠の座標を取得
            var exteriorPoints = RnIntersectionAdder.CalcExteriorPoints(
                data.Forward,
                data.Right,
                data.FirstPoint,
                data.LastPoint,
                data.BorderLength,
                data.LeftSideWalkEdgeLength,
                data.RightSideWalkEdgeLength,
                data.LongerSideWalkEdgeLength,
                data.LeftSideWalkOuterPoint,
                data.RightSideWalkOuterPoint,
                SelectedTIntersectionType
            );

            Handles.color = Color.green;
            Handles.DrawAAPolyLine(exteriorPoints.Select(p => p.Vertex).ToArray());
        }

        /// <summary>
        /// 交差点を実際に作成し、RoadNetworkに追加する
        /// </summary>
        private void AddIntersection()
        {
            var intersection = RnIntersectionAdder.AddIntersection(context.RoadNetwork, selectedEdgeInfo, SelectedTIntersectionType, out var road);

            // OnIntersectionAddedのコールバック実行
            OnIntersectionAdded?.Invoke(intersection, road);
        }

        /// <summary>
        /// 任意の中心、および任意方向・大きさのベクトル(axisX, axisY)を指定し、
        /// 4分の1楕円（0°～90°）上の 6点 (0°,18°,36°,54°,72°,90°) を取得する。
        ///
        ///   P(θ) = center + axisX * cos(θ) + axisY * sin(θ)
        /// </summary>
        public static Vector3[] GetQuarterEllipsePoints(Vector3 center, Vector3 axisX, Vector3 axisY)
        {
            float[] anglesDeg = { 0f, 18f, 36f, 54f, 72f, 90f };
            Vector3[] result = new Vector3[anglesDeg.Length];

            for (int i = 0; i < anglesDeg.Length; i++)
            {
                float deg = anglesDeg[i];
                float rad = deg * Mathf.Deg2Rad;
                float cosVal = Mathf.Cos(rad);
                float sinVal = Mathf.Sin(rad);

                Vector3 pos = center + axisX * cosVal + axisY * sinVal;
                result[i] = pos;
            }
            return result;
        }

        /// <summary>
        /// 交差点の種類を設定
        /// </summary>
        internal void SetIntersectionType(IntersectionType t)
        {
            IntersectionType = t;
        }
    }
}