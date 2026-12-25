using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace RoadRage.UnityRemake
{
    // Reflect the street above the local road plane. The shader fades back to
    // the cubemap on grades and at distance, where a single plane stops fitting.
    [DefaultExecutionOrder(1000)]
    public sealed class CityRoadReflection : MonoBehaviour
    {
        private static readonly int Surface = Shader.PropertyToID("_NYRoadReflection");
        private static readonly int Matrix = Shader.PropertyToID("_NYRoadView");
        private static readonly int Ready = Shader.PropertyToID("_NYRoadReady");
        private readonly UniversalRenderPipeline.SingleCameraRequest request = new();
        private Camera source, mirror;
        private RenderTexture target;
        private RenderTexture water;
        private float nextFrame, nextWater;
        private static readonly int Harbor = Shader.PropertyToID("_HarborMirror");
        private static readonly int HarborView = Shader.PropertyToID("_HarborView");
        private static readonly int HarborReady = Shader.PropertyToID("_HarborReady");

        private void Start()
        {
            source = GetComponent<Camera>();
            var holder = new GameObject("NYC pavement reflection");
            mirror = holder.AddComponent<Camera>();
            mirror.enabled = false;
            var data = mirror.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = data.renderShadows = false;
            data.requiresColorOption = data.requiresDepthOption = CameraOverrideOption.Off;
            target = new RenderTexture(512, 288, 16, RenderTextureFormat.DefaultHDR)
            {
                name = "NYC wet road",
                useMipMap = true,
                autoGenerateMips = true,
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            request.destination = target;
        }

        private void LateUpdate()
        {
            if (!source || !source.enabled || !mirror || Time.unscaledTime < nextFrame) return;
            nextFrame = Time.unscaledTime + 1f / 30f;
            var z = TrafficCarController.PlayerDistance + 8f;
            var normal = Vector3.Cross(RoadPath.ForwardPitched(z), RoadPath.Right(z)).normalized;
            var centre = RoadPath.Center(z, .02f);
            if (Time.unscaledTime >= nextWater && RoadRageBootstrap.TryHarborLevel(z,out float level))
            {
                nextWater=Time.unscaledTime+1f/15f;
                if (!water)
                {
                    var descriptor=target.descriptor;
                    descriptor.width=768;
                    descriptor.height=432;
                    water=new RenderTexture(descriptor) { name="Harbor reflections",
                        wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Trilinear };
                }
                Capture(Vector3.up,new Vector3(0,level,0),water,Harbor,HarborView,HarborReady,4900);
            }
            Capture(normal,centre,target,Surface,Matrix,Ready,155);
        }

        private void Capture(Vector3 normal,Vector3 centre,RenderTexture buffer,int textureId,int matrixId,int readyId,float range)
        {
            request.destination=buffer;
            mirror.CopyFrom(source);
            mirror.enabled = false;
            mirror.cameraType = CameraType.Reflection;
            mirror.useOcclusionCulling = false;
            mirror.farClipPlane = range;
            if (buffer==water)
            {
                mirror.cullingMask=1<<RoadRageBootstrap.HarborLayer;
                mirror.clearFlags=CameraClearFlags.SolidColor;
                mirror.backgroundColor=RenderSettings.fogColor;
            }
            mirror.allowMSAA = false;
            var reflection = Matrix4x4.identity;
            for (int row = 0; row < 3; ++row)
            {
                for (int col = 0; col < 3; ++col)
                    reflection[row, col] -= 2f * normal[row] * normal[col];
                reflection[row, 3] = 2f * normal[row] * Vector3.Dot(normal, centre);
            }
            mirror.transform.position = reflection.MultiplyPoint3x4(transform.position);
            mirror.worldToCameraMatrix = source.worldToCameraMatrix * reflection;
            mirror.ResetProjectionMatrix();
            var viewNormal = mirror.worldToCameraMatrix.MultiplyVector(normal);
            var clip = mirror.worldToCameraMatrix.MultiplyPoint3x4(centre + normal * .09f);
            mirror.projectionMatrix = mirror.CalculateObliqueMatrix(new Vector4(
                viewNormal.x, viewNormal.y, viewNormal.z, -Vector3.Dot(clip, viewNormal)));
            var vp = GL.GetGPUProjectionMatrix(mirror.projectionMatrix, true) * mirror.worldToCameraMatrix;
            var inverted = GL.invertCulling;
            Shader.SetGlobalFloat(readyId, 0);
            Shader.SetGlobalTexture(textureId, Texture2D.blackTexture);
            try
            {
                GL.invertCulling = !inverted;
                RenderPipeline.SubmitRenderRequest(mirror, request);
            }
            finally
            {
                GL.invertCulling = inverted;
            }
            Shader.SetGlobalTexture(textureId, buffer);
            Shader.SetGlobalMatrix(matrixId, vp);
            Shader.SetGlobalFloat(readyId, 1);
        }

        private void OnDisable()
        {
            Shader.SetGlobalFloat(HarborReady, 0);
            Shader.SetGlobalTexture(Harbor, Texture2D.blackTexture);
            Shader.SetGlobalFloat(Ready, 0);
            Shader.SetGlobalTexture(Surface, Texture2D.blackTexture);
        }

        private void OnDestroy()
        {
            if (mirror) Destroy(mirror.gameObject);
            if (target) { target.Release(); Destroy(target); }
            if (water) { water.Release(); Destroy(water); }
        }
    }
}
