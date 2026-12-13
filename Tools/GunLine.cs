using GorillaLocomotion;
using UnityEngine;
using UnityEngine.Rendering;

namespace DTASLOI.Tools;

public class GunLine
{
    private const float MaxDistance = 128f;
    private const float Width = 0.025f;

    private static Material lineMaterial;

    private readonly Color colour;
    private GameObject pointer;
    private Vector3 lineStart;
    private Vector3 lineEnd;
    private float lineWidth;
    private bool visible;

    public GunLine(Color colour)
    {
        this.colour = colour;
        RenderPipelineManager.endCameraRendering += DrawLine;
    }

    public RaycastHit Show(Transform from)
    {
        float scale = GTPlayer.Instance.scale;
        Vector3 start = from.position;
        Vector3 direction = from.forward;

        Physics.Raycast(start + direction * 0.25f * scale, direction, out RaycastHit hit, MaxDistance, DTASLOIUtils.NoInvisLayerMask());
        Vector3 end = hit.collider != null ? hit.point : start + direction * MaxDistance;

        if (pointer == null)
        {
            pointer = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            pointer.name = "DTASLOI_GunPointer";
            Object.Destroy(pointer.GetComponent<Collider>());
            pointer.GetComponent<Renderer>().material = new Material(Shader.Find("GUI/Text Shader"));
        }

        pointer.SetActive(true);
        pointer.transform.position = end;
        pointer.transform.localScale = Vector3.one * (0.2f * scale);

        lineStart = start;
        lineEnd = end;
        lineWidth = Width * scale;
        visible = true;

        return hit;
    }

    public void Hide()
    {
        visible = false;

        if (pointer != null)
            pointer.SetActive(false);
    }

    private void DrawLine(ScriptableRenderContext context, Camera camera)
    {
        if (!visible)
            return;

        if (lineMaterial == null)
            lineMaterial = new Material(Shader.Find("GUI/Text Shader"));

        Vector3 side = Vector3.Cross(lineEnd - lineStart, camera.transform.position - lineStart).normalized * (lineWidth * 0.5f);

        lineMaterial.SetPass(0);
        GL.PushMatrix();
        GL.LoadProjectionMatrix(camera.projectionMatrix);
        GL.modelview = camera.worldToCameraMatrix;
        GL.Begin(GL.QUADS);
        GL.Color(colour);
        GL.Vertex(lineStart - side);
        GL.Vertex(lineStart + side);
        GL.Vertex(lineEnd + side);
        GL.Vertex(lineEnd - side);
        GL.End();
        GL.PopMatrix();
    }
}