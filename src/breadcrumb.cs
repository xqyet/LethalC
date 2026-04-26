using UnityEngine;
using System.Collections.Generic;
using UnityEngine.InputSystem;

namespace LethalESP
{
    public class Breadcrumb : MonoBehaviour
    {
        private readonly List<Vector3> points = new List<Vector3>();

        private float timer = 0f;
        private float pointInterval = 0.5f;
        private float minDistance = 1.5f;

        void Start()
        {
            Debug.Log("[Breadcrumb] Breadcrumb component started");
        }

        void Update()
        {
            if (GameNetworkManager.Instance == null) return;

            var player = GameNetworkManager.Instance.localPlayerController;
            if (player == null) return;

            timer += Time.deltaTime;

            if (timer >= pointInterval)
            {
                timer = 0f;

                Vector3 pos = player.transform.position + Vector3.up * 0.5f;

                if (points.Count == 0 || Vector3.Distance(points[points.Count - 1], pos) >= minDistance)
                {
                    points.Add(pos);
                    Debug.Log("[Breadcrumb] Points: " + points.Count);
                }
            }

            if (Keyboard.current != null && Keyboard.current.bKey.wasPressedThisFrame)
            {
                points.Clear();
                Debug.Log("[Breadcrumb] Cleared");
            }
        }


        private void DrawLine(Vector2 start, Vector2 end, Color color, float width)
        {
            Color oldColor = GUI.color;
            Matrix4x4 oldMatrix = GUI.matrix;

            GUI.color = color;

            float angle = Vector3.Angle(end - start, Vector2.right);
            if (start.y > end.y) angle = -angle;

            GUIUtility.RotateAroundPivot(angle, start);
            GUI.DrawTexture(
                new Rect(start.x, start.y, Vector2.Distance(start, end), width),
                Texture2D.whiteTexture
            );

            GUI.matrix = oldMatrix;
            GUI.color = oldColor;
        }
    }
}