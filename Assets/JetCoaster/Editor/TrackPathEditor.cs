using UnityEditor;
using UnityEngine;

namespace JetCoaster.EditorTools
{
    /// <summary>シーンビューで制御点を選んで動かすと、レールと骨組みがその場で作り直される。</summary>
    [CustomEditor(typeof(TrackPath))]
    public class TrackPathEditor : Editor
    {
        int selected = -1;

        public override void OnInspectorGUI()
        {
            EditorGUI.BeginChangeCheck();
            DrawDefaultInspector();
            if (EditorGUI.EndChangeCheck()) ((TrackPath)target).Rebuild();
        }

        void OnSceneGUI()
        {
            var path = (TrackPath)target;
            Transform space = path.transform;
            for (int i = 0; i < path.ControlPoints.Count; i++)
            {
                Vector3 position = space.TransformPoint(path.ControlPoints[i]);
                float size = HandleUtility.GetHandleSize(position) * 0.07f;
                Handles.color = i == selected ? Color.yellow : Color.cyan;
                if (Handles.Button(position, Quaternion.identity, size, size * 1.5f, Handles.SphereHandleCap)) selected = i;
            }
            if (selected < 0 || selected >= path.ControlPoints.Count) return;

            EditorGUI.BeginChangeCheck();
            Vector3 moved = Handles.PositionHandle(space.TransformPoint(path.ControlPoints[selected]), Quaternion.identity);
            if (!EditorGUI.EndChangeCheck()) return;
            Undo.RecordObject(path, "Move Track Point");
            path.ControlPoints[selected] = space.InverseTransformPoint(moved);
            path.Rebuild();
        }

        void OnEnable() => Undo.undoRedoPerformed += Refresh;
        void OnDisable() => Undo.undoRedoPerformed -= Refresh;

        void Refresh()
        {
            if (target != null) ((TrackPath)target).Rebuild();
        }
    }
}
