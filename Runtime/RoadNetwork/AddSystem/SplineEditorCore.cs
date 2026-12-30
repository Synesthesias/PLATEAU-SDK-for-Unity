using System;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Splines;

// TODO: 置き場所（Runtime/RoadNetwork/AddSystem）に合わせて名前空間を PLATEAU.RoadNetwork.AddSystem にする。
//       このクラスは Editor から Runtime へ移したが、外部のコードからの参照を壊さないよう、移す前の名前空間のままにしている。
//       名前空間を変えてよい破壊的変更の機会（メジャーバージョンの更新など）に変える。
namespace PLATEAU.Editor.RoadNetwork.EditingSystemSubMod
{
    /// <summary>
    /// スプライン編集のコア実装。エディタ非依存の部分のみ分離
    /// </summary>
    public class SplineEditorCore
    {
        private Spline spline;

        // 始点ノット用制約
        private bool startConstrainToLineSegment = false;
        private Vector3 startLineStart;
        private Vector3 startLineEnd;

        // 終点ノット用制約
        private bool endConstrainToLineSegment = false;
        private Vector3 endLineStart;
        private Vector3 endLineEnd;

        /// <summary> 始点・終点について、制約時のtangentの長さ </summary>
        private const float ConstraintTangentLength = 1f;

        public Spline Spline { get => spline; set => spline = value; }

        public SplineEditorCore(Spline spline)
        {
            this.Spline = spline;
        }

        /// <summary>
        /// 始点ノットに対する制約を設定
        /// enable=trueで(lineStart～lineEnd)上に投影
        /// </summary>
        public void SetStartPointConstraint(bool enable, Vector3 lineStart, Vector3 lineEnd)
        {
            startConstrainToLineSegment = enable;
            startLineStart = lineStart;
            startLineEnd = lineEnd;
            UpdateTangentModes();
        }

        /// <summary>
        /// 終点ノットに対する制約を設定
        /// enable=trueで(lineStart～lineEnd)上に投影
        /// </summary>
        public void SetEndPointConstraint(bool enable, Vector3 lineStart, Vector3 lineEnd)
        {
            endConstrainToLineSegment = enable;
            endLineStart = lineStart;
            endLineEnd = lineEnd;
            UpdateTangentModes();
        }

        /// <summary>
        /// 始点ノットを置き、始点での向きを固定する. ノットのないスプラインにだけ置ける
        /// </summary>
        public void AddStartKnot(Vector3 position, Vector3 forward)
        {
            if (GetKnotCount() > 0)
                throw new InvalidOperationException("始点ノットは、ノットのないスプラインにだけ置けます。");

            AddKnotAtT(position, 0f);
            SetStartPointConstraint(true, position, position + Vector3.Cross(Vector3.up, forward).normalized * 0.01f);
        }

        public int GetKnotCount()
        {
            return Spline != null ? Spline.Count : 0;
        }

        public Vector3 GetKnotPosition(int index)
        {
            if (Spline == null || index < 0 || index >= Spline.Count)
                return Vector3.zero;
            return Spline[index].Position;
        }

        public void RemoveKnot(int index)
        {
            if (Spline == null) return;
            if (index < 0 || index >= Spline.Count) return;
            Spline.RemoveAt(index);
            UpdateTangentModes();
        }

        /// <summary>
        /// normalizedTの位置がKnotsの何番目かを返す
        /// Knots[i] ~ Knots[i+1]となるiを返す. ただしt >= 1.0の場合はKnots.Count-1が返る
        /// </summary>
        /// <param name="spline"></param>
        /// <param name="normalizedT"></param>
        /// <param name="index"></param>
        /// <returns></returns>
        private static bool TryGetKnotIndexFromNormalizedT(Spline spline, float normalizedT, out int index)
        {
            index = -1;
            if (spline == null)
                return false;
            int count = spline.Count;
            if (count == 0)
                return false;

            // 単一ノットの場合はカーブが存在しないため、常にその唯一のノットを指す
            if (count == 1)
            {
                index = 0;
                return true;
            }
            
            normalizedT = Mathf.Clamp01(normalizedT);

            // 区間の長さを足し合わせると浮動小数の誤差で全長を超えることがあり、終端が最後の区間の途中と判定されてノットが最後の手前に入るため、長さを比べずに返す。
            if (normalizedT >= 1f)
            {
                index = count - 1;
                return true;
            }

            float totalLength = spline.GetLength();
            float targetDistance = totalLength * normalizedT;

            // 順番にCurveLengthを見ていって超えるindexをチェックする
            float accumulated = 0.0f;
            for( int i = 0; i < spline.Count - 1; ++i )
            {
                float segmentLength = spline.GetCurveLength(i);
                // ==の時は次のインデックスになってほしいので >= ではなく > にする
                if( accumulated + segmentLength > targetDistance )
                {
                    index = i;
                    return true;
                }

                accumulated += segmentLength;
            }
            
            // 誤差で最後の区間まで超えなかった場合はここにくる
            index = spline.Count - 1;
            return true;
        }

        public void AddKnotAtT(Vector3 position, float t)
        {
            if (Spline == null) return;

            int count = Spline.Count;
            if (count == 0)
            {
                var newKnot = new BezierKnot(position, Vector3.forward, -Vector3.forward, Quaternion.identity);
                Spline.Add(newKnot);
                UpdateTangentModes();
                return;
            }

            // tは0~1でSplineの全長に対する位置になる
            // tの位置がノットの何番目かを計算する
            // (ノットが等間隔に配置されているとか限らないので単純にsegmentCount * tだとindexが導出できない)
            if (TryGetKnotIndexFromNormalizedT(Spline, t, out int segmentIndex) == false)
            {
                segmentIndex = 0;
            }
            int insertIndex = Mathf.Clamp(segmentIndex + 1, 1, count);

            var newKnot2 = new BezierKnot(position, Vector3.forward, -Vector3.forward, Quaternion.identity);
            Spline.Insert(insertIndex, newKnot2);
            UpdateTangentModes();
        }

        public void MoveKnot(int index, Vector3 newPosition)
        {
            if (Spline == null) return;
            if (index < 0 || index >= Spline.Count) return;

            int knotCount = Spline.Count;

            // 始点制約
            if (index == 0 && startConstrainToLineSegment)
            {
                newPosition = ProjectPointOnSegment(newPosition, startLineStart, startLineEnd);
            }
            // 終点制約
            else if (index == knotCount - 1 && endConstrainToLineSegment)
            {
                newPosition = ProjectPointOnSegment(newPosition, endLineStart, endLineEnd);
            }

            var knot = Spline[index];
            knot.Position = newPosition;
            Spline.SetKnot(index, knot);
            UpdateTangentModes();
        }

        public void Reset()
        {
            Spline.Clear();
        }

        private Vector3 ProjectPointOnSegment(Vector3 p, Vector3 A, Vector3 B)
        {
            Vector3 AP = p - A;
            Vector3 AB = B - A;
            float magnitudeAB = AB.sqrMagnitude;
            if (magnitudeAB == 0f) return A;
            float u = Vector3.Dot(AP, AB) / magnitudeAB;
            u = Mathf.Clamp01(u);
            return A + AB * u;
        }

        /// <summary>
        /// タンジェントモードを更新する
        /// ・端点ノットに制約が有効な場合、そのノットを線分に垂直なタンジェント
        /// ・中間ノットはAutoSmooth
        /// ・制約がない端点は全てAutoSmooth
        /// </summary>
        private void UpdateTangentModes()
        {
            if (Spline == null) return;

            int count = Spline.Count;
            if (count == 0) return;

            // 全てをAutoSmoothにしてから必要なノットを修正
            for (int i = 0; i < count; i++)
            {
                Spline.SetTangentMode(i, TangentMode.AutoSmooth);
            }

            // 始点ノット
            if (count > 0 && startConstrainToLineSegment)
            {
                Spline.SetTangentMode(0, TangentMode.Broken);
                SetKnotPerpendicularTangents(0, startLineStart, startLineEnd, ConstraintTangentLength);
            }

            // 終点ノット
            if (count > 1 && endConstrainToLineSegment)
            {
                int lastIndex = count - 1;
                Spline.SetTangentMode(lastIndex, TangentMode.Broken);
                SetKnotPerpendicularTangents(lastIndex, endLineStart, endLineEnd, ConstraintTangentLength);
            }
        }

        /// <summary>
        /// 指定ノットのタンジェントを、指定線分に対して垂直な方向に設定
        /// </summary>
        private void SetKnotPerpendicularTangents(int index, Vector3 lineStart, Vector3 lineEnd, float tangentLength)
        {
            Vector3 lineDir = (lineEnd - lineStart).normalized;
            Vector3 perp = GetPerpendicular(lineDir);
            var knot = Spline[index];
            var knotRotation = Quaternion.LookRotation(perp, Vector3.up);
            knot.Rotation.value.x = knotRotation.x;
            knot.Rotation.value.y = knotRotation.y;
            knot.Rotation.value.z = knotRotation.z;
            knot.Rotation.value.w = knotRotation.w;
            knot.TangentIn = new float3(0f, 0f, -tangentLength);
            knot.TangentOut = new float3(0f, 0f, tangentLength);
            Spline.SetKnot(index, knot);
        }

        /// <summary>
        /// dirとほぼ平行でない任意のベクトルを使い、垂直ベクトルを求める
        /// </summary>
        private Vector3 GetPerpendicular(Vector3 dir)
        {
            Vector3 up = Vector3.up;
            if (Mathf.Abs(Vector3.Dot(dir, up)) > 0.9f)
                up = Vector3.right;

            Vector3 perp = Vector3.Cross(dir, up).normalized;
            return perp;
        }

        public Vector3 EvaluateSplineAtT(float t)
        {
            if (Spline == null) return Vector3.zero;
            Spline.Evaluate(t, out var position, out var _, out var _);
            return position;
        }
    }
}
