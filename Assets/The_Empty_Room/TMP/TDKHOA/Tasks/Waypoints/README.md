# Target Waypoint

Reusable HUD marker for a world target. The marker follows the target's screen position, clamps to the edge of the screen, and displays the live distance in meters. Assign a mission ID to show it only while that mission is Active; leave the ID empty for an always-visible marker.

## Setup

1. Create a Canvas with **Screen Space - Overlay** and add an Image for the marker. Add a TextMeshPro text object as its child for the distance label.
2. Create an empty GameObject at the target location, or use the target object's Transform directly. For an overhead marker, set `Target Offset` to a small positive Y value.
3. Add `TargetWaypoint` to an always-active GameObject in the scene.
4. Assign the target Transform, marker RectTransform, and distance TMP text. Player and camera are found automatically when their fields are empty; assign them explicitly when the scene has multiple players or cameras.
5. Assign the scene's MissionManager and the exact MissionDefinition ID to gate the waypoint by mission state.

For TUT-03, assign only the Radio as the target. The waypoint hides when its mission is no longer Active.

The screen-space marker behavior follows the approach in [OBalfaqih's WaypointMarker tutorial](https://github.com/OBalfaqih/Unity-Tutorials/tree/master/Unity%20Tutorials/WaypointMarker), adapted for this project's TextMeshPro HUD and MissionManager.
