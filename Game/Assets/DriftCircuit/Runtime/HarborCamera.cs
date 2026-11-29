using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DriftCircuit
{
    /// <summary>Gives only cameras below the current water surface the underwater color and exposure.</summary>
    internal sealed class HarborCamera : MonoBehaviour
    {
        private UniversalAdditionalCameraData cameraData;
        private LayerMask dryMask;
        private int waterMask;
        private float surfaceHeight;
        private Bounds? waterRegion;
        private bool dryPostProcessing;
        private bool submerged;

        /// <summary>Creates one profile shared by submerged cameras and owned by the race.</summary>
        internal static int BuildVolume(Transform raceRoot, List<Object> owned)
        {
            int layer = LayerMask.NameToLayer("Water");
            var volumeObject = new GameObject("Underwater color") { layer = layer };
            volumeObject.transform.SetParent(raceRoot, false);
            var volume = volumeObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10f;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var color = profile.Add<ColorAdjustments>();
            color.colorFilter.Override(new Color(0.48f, 0.82f, 1f));
            color.postExposure.Override(-0.30f);
            color.saturation.Override(-23f);
            owned.Add(color);
            owned.Add(profile);
            volume.sharedProfile = profile;
            return 1 << layer;
        }

        /// <summary>Captures the camera's normal masks so resurfacing restores its ordinary view.</summary>
        internal void Configure(Camera camera, int mask, float height, Bounds? region)
        {
            cameraData = camera.GetUniversalAdditionalCameraData();
            dryMask = cameraData.volumeLayerMask & ~mask;
            dryPostProcessing = cameraData.renderPostProcessing;
            waterMask = mask;
            surfaceHeight = height;
            waterRegion = region;
            cameraData.volumeLayerMask = dryMask;
        }

        /// <summary>Switches volume masks after the chase camera has settled for the frame.</summary>
        internal void SampleWaterHeight()
        {
            Vector3 position = transform.position;
            float height = position.y - surfaceHeight;
            bool underwater = submerged ? height < 0.08f : height < -0.08f;
            if (waterRegion is Bounds region)
                underwater &= region.Contains(new Vector3(position.x, region.center.y, position.z));
            if (submerged == underwater) return;
            submerged = underwater;
            cameraData.renderPostProcessing = underwater || dryPostProcessing;
            cameraData.volumeLayerMask = underwater ? dryMask.value | waterMask : dryMask.value;
        }
    }
}
