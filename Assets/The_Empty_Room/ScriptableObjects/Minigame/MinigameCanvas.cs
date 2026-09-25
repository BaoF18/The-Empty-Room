using UnityEngine;

public static class MinigameCanvas
{
    public static Camera Bind(Canvas canvas, GameObject player, float planeDistance = 1f)
    {
        if (canvas == null)
            return null;

        Camera playerCam = player != null ? player.GetComponentInChildren<Camera>(true) : null;
        if (playerCam == null)
            playerCam = Camera.main;
        if (playerCam == null)
            return null;

        canvas.worldCamera = playerCam;
        canvas.planeDistance = planeDistance;
        return playerCam;
    }
}
