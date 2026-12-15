# Danh mục Functional Requirements — *The Empty Room*

> **Phạm vi quét:** Toàn bộ source code Unity trong `Assets/The_Empty_Room` (bao gồm `Scripts/`, `ScriptableObjects/`, `TMP/NHQ/`, `TMP/TDKHOA/`, và tài liệu nội bộ `Team/Docs/KyThuat/`).

> **Mục đích:** Làm dữ liệu đầu vào trực tiếp cho **SRS** (đặc tả yêu cầu chức năng, actor, business rules, API, trạng thái) và **SDD** (ánh xạ sang module, class, ScriptableObject, cơ chế đồng bộ mạng).

---

## Tổng quan Phân hệ (System Modules Map)

| Mã nhóm | Phân hệ | Chế độ áp dụng | Thư mục nguồn chính |
| ----- | ----- | ----- | ----- |
| **FR-01** | Quản lý Tài khoản & Xác thực (Auth) | Online / Chung | `Scripts/Auth` |
|  |  |  |  |
| **FR-02** | Cửa hàng & Thanh toán (Store / PayOS) |  | bỏ |
| **FR-03** | Chọn Nhân vật & Ngoại hình | MP | `Scripts/Character` |
| **FR-04** | Điều khiển, Di chuyển, Camera & Tương tác (interactor) | SP & MP | `Scripts/GamePlay/Scripts/Core`, `Input`, `Interaction`, `Doors`, `Flashlight`, `Flags`, `Cheats` |
| **FR-05** | Sinh Bản đồ Thủ tục (Procedural MapGen) | SP & MP | `Scripts/MapGenerator` |
| **FR-06** | Vật phẩm, Túi đồ 6 ô & Ném/Thả | SP & MP | `Scripts/GamePlay/Scripts/Items`, `TMP/TDKHOA/Scripts` |
| **FR-07** | Nhiệm vụ, Cốt truyện, Hội thoại chữ & Waypoint | Chủ yếu SP | `TMP/TDKHOA/Tasks`, `Scripts/Task`, `Scripts/GamePlay/Scripts/Story`, `Scripts/UI/GuideHUD` |
| **FR-08** | Thiết bị Dò tìm & radar dò item(Radar / Sensory) | SP & MP | `Scripts/GamePlay/Scripts/Radar`, `Interaction/RadarSystem`, `SensoryDevice -> không để trong doc` |
| **FR-09** | NPC, Đồng hành, AI Chat Pangea & Chuỗi sự kiện màn chơi | SP | `TMP/TDKHOA/NPC`, `TMP/TDKHOA/PANGEA`, `PangeaTradeElevator`, `Level29_Urania` |
| **FR-10** | Máu, Sát thương & Hệ thống Quái vật AI | SP & MP | `Scripts/Core/HealthySystem`, `Scripts/EnemyAI` |
| **FR-11** | Giải đố & Minigame (9 cơ chế) | Chủ yếu SP (Casino/Lockpick có MP) | `Scripts/GamePlay/Scripts/Puzzles`, `ScriptableObjects/Minigame/LockPick`, `Scripts/MiniGame` |
| **FR-12** | Chơi mạng Co-op, Chiến đấu, Sinh tồn & Voice 3D | MP | `TMP/NHQ/Networking`, `Networking Enemy`, `Voice`, `Bom` |
| **FR-13** | Lưu/Tải, Chuyển cảnh, Cutscene, Âm thanh, Cài đặt & RunEnd | SP & MP | `Scripts/SaveManager`, `TMP/NHQ/SaveGameLocal`, `Scripts/SceneManager`, `Scripts/AudioManager`, `Scripts/UI`, `RunEnd` |

---

* 

---

## FR01: Chọn Nhân vật & Ngoại hình (Character Selection)

**Scripts chính:** `CharacterCatalog`, `CharacterDefinition`, `CharacterSelection`, `CharacterSelectControls`, `CharacterVisualAnchor`, `PlayerCharacterAppearance`.

* **FR-03.1 — Danh mục & Lưu lựa chọn nhân vật:**  
  * Quản lý danh sách nhân vật qua ScriptableObject (`CharacterDefinition`: ID, tên hiển thị, visual prefab, Humanoid Avatar, scale) và lưu lựa chọn vào `PlayerPrefs` (`ter.selectedCharacterId`, mặc định `"kane"`).  
* **FR-03.2 — Đổi nhân vật trong Lobby & Đồng bộ mạng:**  
  * Cho phép người chơi bấm Prev/Next để đổi nhân vật khi đang ở các scene Lobby (`Home`, `Home 1`, `Multiplayer`, `Multiplayer 1`) và còn sống.  
  * Đồng bộ ID nhân vật qua `NetworkVariable<FixedString32Bytes>` (Owner write, Everyone read).  
  * Khi đổi model runtime: tháo/gắn lại `HeldItemController`, cập nhật `Animator.avatar` \+ `Rebind()`, gắn lại `FirstPersonArmRig`, xóa cache đầu của camera và cập nhật danh sách mesh ẩn ở góc nhìn thứ nhất (`PlayerVisibilityController`).

---

## FR-02: Điều khiển, Di chuyển, Camera & Tương tác Lõi

**Scripts chính:** `PlayerInputReader`, `PlayerMovementController`, `PlayerMovementData`, `PlayerCameraController`, `LookFocusController`, `PlayerInteractionLock`, `PlayerInteractor`, `InteractionGate`, `DoorInteractable`, `DoorAutoCloseZone`, `FlashlightController`, `FlashlightStation`, `StaringEye`, `GameFlagStore`, `CheatCodes`.

* **FR-04.1 — Hệ thống Input phân tách Local/Remote:**  
  * Sử dụng Unity Input System (`IPlayerActions`), chỉ kích hoạt trên Local Owner (tránh xung đột trong Multiplayer) và tự khóa điều khiển gameplay khi ở scene Lobby.  
  * Phím chính: `WASD` (di chuyển), `Shift` (chạy), `C` (khom), `Space` (nhảy), `E` (tương tác / dùng item / hồi sinh / skip thoại), `G` (vứt đồ), `F` (đèn pin), `R` (radar), `T` (giữ mượn thị giác), `Alt` (giữ khóa góc nhìn), `1–6` (chọn ô đồ), `Q` (mở rộng HUD nhiệm vụ), `J` (nhật ký nhiệm vụ), `Tab` (đóng GuideHUD / chuyển màn radar), `Esc` (đóng UI / menu cài đặt).  
* **FR-04.2 — Di chuyển & Vật lý nhân vật:**  
  * Hỗ trợ đi bộ (`3 m/s`), chạy tới (`6 m/s`, chỉ khi tiến về phía trước), khom (`1.5 m/s`, giảm chiều cao `CharacterController` 50% và kiểm tra `SphereCast` phía trên đầu để không đứng dậy xuyên trần), nhảy (`JumpForce = 4`, cấm nhảy khi khom hoặc bị gục), và bò khi bị gục (`Downed`).  
  * Hỗ trợ hiệu ứng tạm thời: tăng tốc (`ApplySpeedBoost`), choáng (`ApplyStun`), lưu vị trí an toàn cuối cùng khi chạm đất (`LastSafePosition`).  
  * Khi `PlayerInteractionLock.IsBusy` bật: khóa di chuyển/nhảy/xoay camera nhưng vẫn áp dụng trọng lực.  
* **FR-04.3 — Camera góc nhìn thứ nhất & Look Focus:**  
  * Xoay chuột theo độ nhạy tùy chỉnh (`1–50`, lưu `PlayerPrefs`), rung đầu theo bước chân (`head-bob`), nghiêng camera khi di chuyển ngang, hạ tầm mắt khi khom.  
  * Hỗ trợ khóa nhìn cưỡng bức (`StartForcedLookAt`) cho jumpscare và vùng tập trung ánh nhìn (`LookFocusZone` \+ giữ `Alt` để xoay mượt về mục tiêu).  
  * Âm thanh bước chân/nhảy/tiếp đất 3D theo loại bề mặt (`Wood`, `Concrete`, `Metal`, `Carpet`).  
* **FR-04.4 — Tương tác phổ quát (`IInteractable`, `InteractionGate`, `GameFlagStore`):**  
  * Raycast tầm `3m` từ camera; hiển thị prompt tương tác hoặc `LootGlanceUI` (với vật phẩm nhặt được).  
  * Kiểm tra điều kiện mở khóa qua `InteractionGate` (yêu cầu cờ trong `GameFlagStore` **hoặc** vật phẩm trong `Inventory`, tùy chọn tiêu hao vật phẩm khi dùng).  
  * Ưu tiên xử lý khi bấm `E`: (1) Tương tác `IInteractable` đang nhìn (hoặc giữ `E` hồi sinh đồng đội) → (2) Bỏ qua/tiếp tục thoại → (3) Kích hoạt/dùng vật phẩm đang cầm → (4) Đọc lại tài liệu cốt truyện đang cầm.  
* **FR-04.5 — Cửa & Tự đóng khóa (`DoorInteractable`, `DoorAutoCloseZone`):**  
  * Mở cửa xoay mượt `90°` khi đạt điều kiện `InteractionGate`, tắt collider chắn và bật cờ `openedFlag`.  
  * Hỗ trợ vùng bẫy tự đóng sầm và khóa lại cửa sau khi người chơi bước vào phòng (`DoorAutoCloseZone`), có thể đổi sang yêu cầu cờ mới.  
* **FR-04.6 — Đèn pin & Trạm sạc (`FlashlightController`, `FlashlightStation`):**  
  * Chỉ bật được khi đang cầm item `"flashlight"` và pin ≥ 4%. Tiêu hao `8%/giây` (tối đa 100%), tự tắt khi cất hoặc hết pin, đồng bộ trạng thái bật/tắt trong Multiplayer.  
  * Cung cấp kiểm tra chiếu sáng (`IsIlluminating`: khoảng cách \+ góc nón \+ raycast không bị che khuất) cho quái và bẫy.  
  * Trạm sạc (`FlashlightStation`) hồi 100% pin khi tương tác.  
* **FR-02.7 — Hệ thống Mã gian lận (Cheat Codes):**  
  * Lắng nghe chuỗi phím chữ/số toàn cục (tự tạm dừng khi đang gõ trong `InputField`) để kích hoạt sự kiện debug/test (như `skipmini`, `win`, `lose`).

**FR-04.9 (`ItemInteractableMover`):** ItemInteractableMover.cs — Nội thất/vật cản mở hoặc xê dịch nhiều bộ phận (`Rotate`/`Translate`/`Both`), 5 easing profile, toggle/one-way, âm thanh 3D, đồng bộ mạng qua `MoverNetworkSync`.

---

## FR-03: Hệ thống Sinh Bản đồ Thủ tục (Procedural Map Generation)

**Scripts chính:** `WorldGenerator`, `FloorGenerator`, `CeilingGenerator`, `RoomGenerator`, `WallGenerator`, `MazeGenerator`, `LoopGenerator`, `SpecialRoomGenerator`, `StoryRoomPrefabSpawner`, `WallResolver`, `WallTopologyResolver`, `FloorBuilder`, `CeilingBuilder`, `WallBuilder`, `ObjectSpawner`, `PlayerMapPlacement`.

* **FR-05.1 — Sinh thế giới đa tầng, đa chunk theo Seed:**  
  * Hỗ trợ cấu hình `floorCount`, `chunkCountX/Y`, `chunkSize`, `cellSize (5m)`, `floorHeight (5m)`, `loopChance`.  
  * Singleplayer đọc `GameSeed` từ `PlayerPrefs`; Multiplayer chờ Server đồng bộ layout (`chunkSize`, `loopChance`) và `seed` để mọi client sinh map giống hệt nhau.  
* **FR-05.2 — Pipeline sinh cấu trúc phòng & mê cung:**  
  * Chia lưới thành các phòng chữ nhật (`1×1` đến `4×4` ô) → dựng tường → chạy DFS tạo mê cung liên thông → đục thêm tường theo `loopChance` để tạo vòng lặp → gộp đoạn tường thẳng hàng và phân loại khớp nối (`Straight`, `Corner`, `T`, `Cross`).  
* **FR-05.3 — Đặt Phòng Cốt truyện / Phòng Đặc biệt theo độ ưu tiên:**  
  * Duyệt danh sách `StoryRoomDefinition` theo thứ tự ưu tiên (không chồng lấn ô đã chiếm), hỗ trợ vị trí cố định hoặc ngẫu nhiên, số lượng sinh (1 lần hoặc theo khoảng), thay thế sàn/trần, xóa tường trong và xoay prefab phù hợp kích thước phòng.  
* **FR-05.4 — Dựng hình 3D & Rải vật thể trang trí (Props):**  
  * Dựng prefab sàn, trần, tường theo số kết nối (`NoConnection`/`OneConnection`/`TwoConnections`) và khớp nối (`Junction`).  
  * `ObjectSpawner` rải props ngẫu nhiên theo raycast bề mặt với thứ tự tọa độ tất định (đảm bảo đồng bộ MP).  
* **FR-05.5 — Đặt vị trí người chơi & Chống rơi xuyên map (`PlayerMapPlacement`):**  
  * Khi map sẵn sàng, nếu người chơi không đứng trên sàn hợp lệ sẽ tự dịch chuyển về ô đi được gần nhất.  
  * Giám sát độ cao `Y` mỗi frame; nếu rơi thấp hơn tầng thấp nhất `2m`, tự đưa về điểm an toàn gần nhất hoặc điểm cố định và triệt tiêu vận tốc rơi.

---

## FR-04: Vật phẩm, Túi đồ 6 ô & Cơ chế Ném/Thả

**Scripts chính:** `TER.Items.Inventory`, `TER.TDKHOA.Items.Inventory`, `InventoryToolbarUI`, `InventoryPresistence`, `ItemDefinition` (+ các lớp con), `ItemPickup`, `ChestInteractable`, `LootDrop`, `HeldItemController`, `ItemDropController`, `ItemThrowController`, `NetworkItemSync`, `IThrowablePayload`.

* **FR-06.1 — Túi đồ Hotbar 6 ô & Lưu trữ:**  
  * Giới hạn 6 ô đồ (`1–6`), bấm lại ô đang chọn để cất về tay không (`1`), tự cầm vật phẩm mới nhặt nếu đang tay không.  
  * Thanh công cụ HUD tự hiện khi đổi ô/nhặt/vứt và tự mờ đi sau `1.5s`.  
  * Tự động lưu/tải danh sách ID vật phẩm xuống `PlayerPrefs` (`InventoryPresistence`) và đồng bộ khi chuyển màn.  
* **FR-04.2 — Phân loại & Hiệu ứng sử dụng vật phẩm:**  
  * `RestorativeItemDefinition` \+ `PlayerItemConsumer`: Hồi máu tức thời (Potion) hoặc hồi máu có thời gian vận lực (Medkit; bị ngắt khi chết/tắt mà không mất vật phẩm).  
  * `BombItemDefinition` \+ `PlayerBombHandler`: Bấm `E` để kích ngòi bom trên tay (đếm ngược `5s`, phát nổ trên tay nếu không kịp ném); chuột trái để ném.  
  * `WeaponItemDefinition`, `Key`, `Story`, `PuzzlePiece`, `Flashlight`.  
* **FR-04.3 — Nhặt đồ, Rương khóa & Rơi Loot:**  
  * Nhặt vật phẩm (`ItemPickup`) phát animation, phụ đề, tự mở bảng đọc nếu là loại `Story`, tự đăng ký `RadarPing` nếu được cấu hình, và đồng bộ xóa vật phẩm trên mạng trong MP.  
  * Rương (`ChestInteractable` \+ `LootDrop`): Mở khóa bằng `InteractionGate` hoặc cờ từ minigame (như Lockpick), rơi vật phẩm cố định hoặc quay ngẫu nhiên theo bảng trọng số (`lootTable`, đồng bộ `lootIndex` từ server trong MP).

* **FR-06.4 — Cầm vật phẩm, Vứt (`G`) & Ném có lực (Chuột trái):**  
  * `HeldItemController` dựng bản sao visual trên tay phải (hoặc vị trí cầm Radar), đồng bộ vật phẩm đang cầm với người chơi khác.  
  * Bấm `G` phát animation vứt và sinh lại `ItemPickup` phía trước (server-authoritative trong MP).  
  * Giữ chuột trái để tích lực ném (`0–1s`, vận tốc `2–10 m/s`), thả để phóng vật thể gắn payload mô-đun: `ExplosionImpactPayload` (nổ AoE tức thì khi trúng quái hoặc hẹn giờ dưới đất), `DirectDamageImpactPayload` (sát thương \+ choáng đơn mục tiêu), `HazardSpawnImpactPayload` (sinh vũng dầu trên bề mặt phẳng).

**FR-06.5 (`CoinPickup` \+ HUD & Notification):** CoinPickup.cs, PlayerCoinHUD.cs, CurrencyPickupNotificationUI.cs — Nhặt xu 3D độc lập với hotbar (SP lưu `PlayerPrefs`, MP qua `RequestPickupCoinServerRpc` kiểm tra sống \+ khoảng cách `≤5m` \+ cộng `teamCoins`), HUD hiển thị số xu, và toast thông báo cộng dồn (`+1 → +2 → +3`).

---

## FR-05: Nhiệm vụ, Cốt truyện, Phụ đề & Chỉ dẫn

**Scripts chính:** `MissionManager`, `ObjectiveManager`, `TaskHudController`, `MissionJournalController`, `MissionCompletionFeedback`, `TargetWaypoint`, `TaskManager` (legacy), `StoryInspectable`, `StoryInspectUI`, `StorySubtitleUI`, `SubtitleTriggerZone`, `SubtitleChainInteractable`, `GuideHUD`.

* **FR-07.1 — Quản lý Nhiệm vụ & Mục tiêu (`TMP/TDKHOA/Tasks`):**  
  * Hỗ trợ nhiều nhiệm vụ đồng thời theo nhóm `Main`, `Side`, `Secret` và vòng đời `Locked → Available → Active → Completed / Failed`.  
  * Cơ chế kích hoạt (`OnStart`, `AutoActive`, `RequireAccept`) và mở khóa theo tín hiệu (`Any` / `All` kết nối với `GameFlagStore` và `MissionEventChannel`).  
  * Mục tiêu hỗ trợ chạy tuần tự (`Sequential`) hoặc song song (`Parallel`), mục tiêu tùy chọn (`IsOptional`), điều kiện hoàn thành/thất bại qua tín hiệu, cờ hoặc vật phẩm trong túi (`InventoryObjectiveChecker`).  
  * Cho phép ghim 1 nhiệm vụ (`PinMission`), mặc định ưu tiên `Main > Side > Secret`. Hỗ trợ bảo toàn tiến độ khi chuyển cảnh (`PersistProgressAcrossSceneLoads`).  
* **FR-07.2 — Giao diện Nhiệm vụ & Waypoint 3D:**  
  * HUD góc màn hình (`TaskHudController`, bấm `Q` để thu gọn/mở rộng) và Nhật ký đầy đủ (`MissionJournalController`, bấm `J` để xem chi tiết/ghim nhiệm vụ).  
  * `MissionCompletionFeedback` hiển thị thông báo hoàn thành (`1–5s`) và trì hoãn mở nhiệm vụ kế tiếp để tránh chồng chéo UI.  
  * `TargetWaypoint` chiếu tọa độ 3D lên màn hình kèm khoảng cách mét, ghim sát mép khi ngoài tầm nhìn và tự ẩn khi hoàn thành mục tiêu/nhặt đủ đồ.  
* **FR-07.3 — Hệ thống Task tuyến tính đơn giản (`Scripts/Task` — Legacy):**  
  * Quản lý 1 task duy nhất tại một thời điểm theo `taskOrder` tăng dần (chống nhảy cóc bằng `requiredPreviousOrder`), đếm tiến độ subtask qua `TaskEvents`, lưu `Current_Task_Order` vào `PlayerPrefs`. *(Xem Ghi chú SDD cuối tài liệu).*  
* **FR-07.4 — Tài liệu cốt truyện, Phụ đề chạy chữ & GuideHUD:**  
  * `StoryInspectUI`: Mở bảng đọc thư/tài liệu (khóa di chuyển, phát lồng tiếng nếu có, đóng bằng `E`/`Esc`), tắt chấm Radar sau khi đọc.  
  * `StorySubtitleUI`: Hiển thị hội thoại/độc thoại chạy chữ từng ký tự, hỗ trợ lồng tiếng, skip bằng `E`/`Esc`, kích hoạt qua vùng trigger (`SubtitleTriggerZone`), tương tác đơn (`SubtitleInteractable`) hoặc chuỗi nhiều bước theo cờ (`SubtitleChainInteractable`).  
  * `GuideHUD`: Hiển thị giới thiệu tầng/màn chơi với hiệu ứng giải mã số sci-fi (`RollNumber`) và bảng hướng dẫn đóng bằng phím `Tab`.

---

## FR-06: Thiết bị Dò tìm (Radar)

**Scripts chính:** `RadarDisplay`, `RadarHoldGate`, `RadarMapBaker`, `RadarPing`, `RadarRegistry`, `MissionRadarMarker`, `RadarScreenState`, `RadarSystem`, `SensoryDevice`.

* **FR-08.1 — Radar Bản đồ Holographic (`RadarDisplay` \+ `RadarMapBaker`):**  
  * Chỉ hiển thị khi người chơi đang cầm thiết bị Radar (`Id == "R1"`); hỗ trợ chuyển qua lại 3 màn hình (`Menu`, `Distance`, `Map`) và nhớ trạng thái giữa các lần cất/lấy.  
  * Tự động render bản đồ từng tầng từ `WorldData` thành texture `RGBA32` (sàn, phòng đặc biệt, tường khử răng cưa \+ viền phát sáng) và hiển thị xoay theo hướng nhìn người chơi (tầm quét `40m`).  
  * Hiển thị các điểm `RadarPing` cùng tầng theo màu danh mục (`Item`, `Story`, `Key`), tự ghim mũi tên định hướng ở viền radar cho mục tiêu quan trọng hoặc nhiệm vụ đang hoạt động (`MissionRadarMarker`).  
* **FR-06.2 — Radar Đo khoảng cách Quái vật (`RadarSystem`):**  
  * Hoạt động khi đang ở màn hình `Distance`; bấm `R` để bật/tắt quét, phát sóng xung 3D và phát tín hiệu `OnRadarSignalBroadcast` (thu hút `StaticDistanceEnemy`).  
  * Đo khoảng cách tới `StaticDistanceEnemy` gần nhất, tăng tần suất bíp và đổi màu cảnh báo (`>8m` trắng / `≤8m` vàng / `≤3m` đỏ).  
  * Có thanh thời lượng an toàn `3s` (nạp lại bằng Pin `BatteryItemDefinition`); đồng bộ hiệu ứng và âm thanh 3D cho người chơi khác.

---

## FR-07: NPC, Đồng hành, AI Chat Pangea & Chuỗi Sự kiện Màn chơi

**Scripts chính:** `NPCInteraction`, `NPCDialogueUI`, `NPCMovement`, `NPCCompanionHandler`, `NPCCombatHandler`, `PangeaAIManager`, `PangeaChatUI`, `PangeaTraderController`, `PangeaQuizHandler`, `TradingDesk`, `PangeaElevatorHandler`, `PangeaElevatorRepairer`, `UraniaRoomPatrol`, `UraniaDoor`, `UraniaStopPointTrigger`.

* **FR-09.1 — Hội thoại phân nhánh & Điều khiển NPC:**  
  * Bấm `E` nói chuyện (khóa điều khiển, xoay NPC và camera đối diện nhau); hỗ trợ chuỗi hội thoại tự tiến triển theo nhiệm vụ, phân biệt lần gặp đầu (`OpeningNode`) và gặp lại (`RevisitNode`), lựa chọn có điều kiện, biểu cảm animation và phát tín hiệu nhiệm vụ khi kết thúc.  
  * Lệnh bằng khối lập phương: cầm `NPC_YellowCube` để NPC đi theo; dùng `NPC_GreenCube` để chỉ điểm cho NPC đi tới (tối đa `10m`).  
  * Hỗ trợ bị quái `AbductorEnemy` tóm và kéo đi (`IDraggable`), tạm khóa hội thoại trong lúc bị kéo/đứng dậy.  
* **FR-09.2 — Đồng hành (`NPCCompanionHandler`) & Chiến đấu trừng phạt (`NPCCombatHandler`):**  
  * Đi theo người chơi bằng NavMesh (giữ khoảng cách `2.5m`), có cơ chế chống kẹt tự dịch chuyển ra sau lưng nếu bị bỏ xa `≥12m` hoặc kẹt `≥4s`.  
  * Khi bị chọc giận/thua cược: rút dao rượt đuổi (`5 m/s`), đâm 1 nhát (`35 HP`), rồi quay về vị trí cũ.  
* **FR-09.3 — Chat AI Pangea tích hợp Gemini (`POST /api/Pangea/chat`):**  
  * Gửi lịch sử 6 lượt chat gần nhất tới backend proxy (kèm JWT nếu đã đăng nhập) với system prompt kinh dị tâm lý song ngữ Việt/Anh (`gemini-flash-lite-latest`).  
  * Hiển thị giao diện chat (`PangeaChatUI`) có hiệu ứng gõ chữ và trạng thái đang suy nghĩ.  
  * Tự động chuyển sang bộ câu trả lời dự phòng theo từ khóa song ngữ khi mất mạng hoặc API timeout (`15s`).  
* **FR-09.4 — Chuỗi sự kiện Trao đổi & Sửa Thang máy với Pangea (`PangeaTradeElevator`):**  
  * **AI Trade Quiz:** Pangea sinh 3 câu hỏi đố vui qua Gemini (có ngân hàng câu hỏi offline dự phòng), chơi Bo3 giới hạn `15s`/câu. Thắng (`≥2/3`) được chọn nhận dao bí mật hoặc mở kính tủ `TradingDesk` để lấy 1 trong 3 vật phẩm (sau đó khóa 2 món còn lại); thua (`≥2` sai) bị Pangea đuổi đâm `35 HP`.  
  * **Sửa thang máy thoát hiểm:** Kiểm tra thang máy hỏng (`elevator_broken_found`) → nhận nhiệm vụ từ Pangea → thu thập 3 linh kiện (`key_1`, `key_2`, `key_3`) → dẫn Pangea tới gần thang máy (`≤5m`) → cúp điện cabin, Pangea sửa trong `12s` → bật đèn xanh, mở cửa và chuyển màn (tự lưu túi đồ).  
* **FR-09.5 — Chuỗi sự kiện Phòng Urania — Level 29 (`Level29_Urania`):**  
  * Vào phòng kích hoạt `UraniaRoom` và tuần tra theo điểm (`UraniaRoomPatrol`).  
  * Cửa thoát đa giai đoạn (`UraniaDoor`): chưa có chìa → báo khóa & bật tín hiệu; có chìa nhưng chưa chọn → triệu hồi Urania chắn trước cửa kích hoạt hội thoại **Lựa chọn cuối** (*Ở lại*: tiếp tục tuần tra, giữ chìa; *Đi tiếp*: Urania dừng tương tác vĩnh viễn, cho phép mở cửa thoát màn và đóng sầm cửa phía sau).

---

## FR-08: Máu, Sát thương & Hệ thống Quái vật AI

**Scripts chính:** `HealthComponent`, `DamageDealer`, `HealthBarManager`, `HealthBarTarget`, `EnemyBase`, `StoryEnemyDirector`, `NightParadeDirector`, `ObungaPhaseManager`, cùng 7 class quái chuyên biệt.

* **FR-08.1 — Hệ thống Máu, Sát thương & Thanh máu HUD:**  
  1. `HealthComponent`: hỗ trợ miễn nhiễm sát thương khi ở trong, khi có khiên bảo vệ hồi sinh (`GrantRespawnSafety`), đang gục (`ignoreFurtherDamage`), scale máu theo GDD, chặn cái chết (`OnBeforeDeath`) cho cơ chế gục/hồi sinh trong MP, và đồng bộ Server-authoritative.  
  2. `DamageDealer`: gây sát thương và choáng (`ApplyStun`), chặn quái tự đánh nhau và quái đã chết gây sát thương.  
  3. `HealthBarManager`: quản lý tập trung thanh máu trên đầu quái (`Standard`, `Elite`) và thanh máu `Boss` ghim đỉnh màn hình; giới hạn tối đa 6 thanh cùng lúc, kiểm tra tầm nhìn (LoS), tự ẩn khi mở UI, có thanh sát thương trễ (delayed bar).  
* **FR-08.2 — Nền tảng AI & Đạo diễn sinh quái Singleplayer:**  
  1. Máy trạng thái chung (`Idle`, `Patrol`, `Suspicious`, `Estimating`, `Approaching`, `Searching`, `Chasing`, `Attacking`, `Stun`, `Dead`), tuần tra thông minh né tường/tách đàn/tránh kẹt, choáng kèm VFX sao xoay và âm thanh 3D.  
  2. `StoryEnemyDirector`: tự bake NavMesh, sinh quái theo pha (`Window`/`Cooldown`), giới hạn số lượng theo tầng (`4`) và toàn map, ưu tiên điểm spawn xa người chơi (`≥12m`), tạm dừng khi người chơi mở UI hoặc chết, đóng băng quái ở tầng khác.  
  3. `NightParadeDirector`: sự kiện cúp điện theo chu kỳ `90s` → nhấp nháy đèn cảnh báo → tắt toàn bộ đèn `30s` và thả bầy 12 quái (`2 Hunter` \+ `10 ParadeRoamer`) → khôi phục đèn & thu hồi quái. Bị tắt vĩnh viễn khi hack xong máy tính (`t05_computer_hacked`).  
  4. `ObungaPhaseManager`: điều phối boss đa pha từ `TheWatcherEnemy` (Pha 1\) sang `ThatThingEnemy` (Pha cuối).  
* **FR-08.3 — Hành vi đặc trưng của 7 chủng loại Quái vật:**  
  1. **`AbductorEnemy` (Kẻ bắt cóc):** Tàng hình tuần tra theo điểm quan tâm, phát hiện mục tiêu `IDraggable` (`12m`/`110°`), tóm bằng Hand IK và kéo lùi `10m`; thả nạn nhân nếu chịu `≥30` sát thương, sau đó rút lui.  
  2. **`NightParadeEnemy` (Bầy cúp điện):** `Hunter` tự định vị đến `15m` rồi chuyển sang tầm nhìn trực tiếp; `ParadeRoamer` diễu hành ngang hành lang; hỗ trợ người chơi trốn trong tủ/sau cửa (tìm kiếm `4s` rồi bỏ đi).  
  3. **`SensoryBorrowEnemy` (Kẻ mượn giác quan):** Tích tụ phẫn nộ (`5s`) khi bị nhìn thẳng, hoặc người chơi xâm phạm vùng cá nhân (`3.5m`, xoay cổ `180°` theo người chơi; vào `1.6m` nổi điên ngay). Đầy phẫn nộ sẽ bẻ khớp và `SuperChase` (`7 m/s`, tấn công nhanh).  
  4. **`ShadowDiverEnemy` (Thợ lặn bóng tối):** Luân phiên rình rập và săn đuổi (tối đa 1 thợ săn toàn map cùng lúc), gây nhiễu glitch camera trong `15m`; **khắc chế bằng đèn pin** (bị chiếu sẽ bỏ chạy `12 m/s` trong `3.5s`); có đòn kết liễu jumpscare làm tối đèn xung quanh.  
  5. **`StaticDistanceEnemy` (Quái phản ứng Radar):** Nghe tín hiệu `RadarSystem`: quét liên tục `3s` bắt đầu tiếp cận, `5s` tăng độ chính xác truy đuổi; tắt radar sẽ tìm mù quanh vị trí cuối `6s` rồi tản đi.  
  6. **`TheWatcherEnemy` (Obunga Pha 1):** Sống sót `90s` để sang Pha cuối. Dịch chuyển xuất hiện trước/bên cạnh người chơi với kích thước ngẫu nhiên (`1.2–2.5×`). Đi xa (`≥16m`) nó dịch chuyển theo; tiến lại gần (`≤3.5m`) sẽ cười, biến mất `2–4s` rồi jumpscare kết liễu.  
  7. **`ThatThingEnemy` (Obunga Pha cuối):** Đứng dạng sprite 2D chờ người chơi nhìn vào → biến hình thành model 3D (zoom FOV, lóa mắt) → truy đuổi `10 m/s`, làm nhấp nháy đèn toàn map và hất văng đồ vật (`3.5m`) → jumpscare ở `1.2m`; có thể hồi sinh tối đa 2 lần sau `120s`.

---

## FR-09: Giải đố & Minigame (9 Cơ chế)

**Scripts chính:** `CombinationLockPuzzle`, `GoBoardInteractable`/`GoBoard`/`GoAi`, `TerminalHackingManager`, `PouringPuzzleHub`/`PouringPuzzleSession`, `LockPick`/`LockpickInteraction`, `CasinoGame`, `GameLiveOrDieManager`/`SinkholeController`, `ParkingMiniGame`, `SafeKeypadUI`.

* **FR-11.1 — Cờ vây 19×19 (`GoBoard` \+ `GoAi`):** Đầy đủ luật cờ vây (ăn quân, khí, cấm tự sát, luật Ko/Superko bằng Zobrist hash, Komi 5.5, tính điểm diện tích, kết thúc khi 2 lượt bỏ qua liên tiếp). AI dùng MCTS \+ RAVE với 3 độ khó (`Easy`/`Medium`/`Hard`). Thắng bật `go_won`, thua bật `go.failed` (cho chơi lại).  
* **FR-09.2 — Hack Máy tính (`TerminalHackingManager`):** Lưới nhớ đường `4×4` gồm `Start`, `End`, `Safe` và `Virus` (nhấp nháy rồi ẩn). Giữ chuột trái kéo đi qua **toàn bộ** ô an toàn từ Start đến End mà không chạm Virus hay thả chuột. Sai bị khóa hệ thống `8s` (`terminal_failed`); thắng bật `terminal_cleared`.  
* **FR-11.3 — Đong nước (`PouringPuzzle`):** Chuyển nước giữa nhiều bình có dung tích khác nhau (mặc định 8L / 5L / 3L, mục tiêu 4L & 4L) cho đến khi đạt tất cả `WinRules` → bật `pour_done`.  
* **FR-11.4 — Bẻ khóa (`LockPick`):** Di chuyển chuột xoay thanh bẻ (`90°` đến `+90°`) tìm góc bí mật ± `10°`, giữ `D` xoay ổ khóa. Mở khóa thành công bật `unlockFlag` (trong MP đồng bộ mở rương qua `ChestNetworkSync`).  
* **FR-11.5 — Máy đánh bạc Casino (`CasinoGame`):** Tốn 2 xu/lượt (dùng `PlayerPrefs` ở SP hoặc `teamCoins` server-authoritative ở MP), kéo cần quay 3 cuộn. Trả thưởng cố định: 3 Xu (+12 xu), 2 Xu (+5 xu), 3 Item (rơi 5 vật phẩm 3D), 2 Item (rơi 3 vật phẩm 3D), không trúng (+2 xu hoàn vốn).  
* **FR-09.6 — Mê cung Lục giác *Live Or Die* (`SinkholeController` \+ `GameLiveOrDieManager`):**  
  * Đủ 2 chìa khóa sẽ mở hố sụt trên sàn; rơi xuống sẽ lưu trạng thái, xóa tạm túi đồ và chuyển sang màn `LiveOrDie 1`.  
  * Giới hạn **30 giây/phòng** (báo động ở 10s cuối); bước sang phòng mới sẽ khóa chặt phòng cũ (cấm quay đầu) và khiến 3 quái di chuyển 1 bước trên đồ thị lục giác (lảng vảng hoặc dùng BFS săn đuổi nếu người chơi nán lại).  
  * Áp dụng **luật Josephus** chỉ để mở 1 cửa thoát hợp lệ duy nhất; chọn sai cửa sẽ phạt sinh thêm quái ngay trong phòng. Thoát thành công bật `Sinkhole_Cleared`, hoàn trả túi đồ và hiện chìa khóa thưởng thứ 3\.  
* **FR-11.7 — Đỗ xe trên TV 2D (`ParkingMiniGame`):** Lái xe góc nhìn từ trên xuống (`WASD`/mũi tên), va chạm chướng ngại vật sẽ nảy lại \+ còi \+ rung màn hình; đỗ đúng ô sẽ lưu `TV_Parking_Completed` và hiện vé đỗ xe chứa mật khẩu 4 số (mặc định `3482`).  
* **FR-11.8 — Két sắt điện tử (`SafeKeypadUI`):** Bàn phím LCD 4 số (tự kiểm tra khi đủ 4 ký tự). Nhập sai nháy LED đỏ \+ rung `ERR-`; nhập đúng (`3482`) nháy LED xanh, lưu `Safe_Box_Unlocked`, xoay mở cửa két và lộ chìa khóa bên trong.

---

## FR-10: Chơi mạng Co-op, Chiến đấu, Sinh tồn & Voice 3D

**Scripts chính:** `UnityServicesManager`, `SessionManager`, `MultiplayerUIManager`, `RoomConfigUI`, `MapSyncManager`, `PlayerVisibilityController`, `PlayerNetworkSync`, `ChestNetworkSync`, `MoverNetworkSync`, `CombatFloorDirector`, `BaseSafeZone`, `PlayerMeleeAttack`, `ThrowableBomb`, `PlayerSurvivalState`, `PlayerSpectatorController`, `EnemySpawnerNetwork`, `EnemyNetworkSync`, `VivoxManager`, `PlayerVoiceSync`.

* **FR-12.1 — Phòng chờ & Quản lý Phiên chơi (`SessionManager`, `MultiplayerUIManager`, `RoomConfigUI`):**  
  * Tối đa **4 người/phòng** (tối thiểu 2 người để bắt đầu, hỗ trợ solo test trong Editor).  
  * Tạo phòng công khai hoặc có mật khẩu, tìm kiếm theo tên (tự làm mới mỗi `5s`), vào phòng theo danh sách hoặc Join Code, popup nhập mật khẩu và thông báo ngắt kết nối.  
  * Host cấu hình Độ khó (`Easy`/`Medium`/`Hard`) và Số tầng/vòng chơi (`1–10`), đồng bộ real-time sang Client kèm bảng tóm tắt thông số (kích thước map, chỉ tiêu diệt quái, giới hạn quái sống, hệ số máu quái).  
* **FR-12.2 — Đồng bộ Thế giới, Người chơi, Tương tác & Quái vật:**  
  * `MapSyncManager`: Đồng bộ seed & layout từ Server, dựng map, đặt `BaseSafeZone`, rải vật phẩm tất định, xếp 4 người chơi vào 4 vị trí và báo sẵn sàng lên `CombatFloorDirector`.  
  * `PlayerNetworkSync`: Đồng bộ di chuyển/góc nhìn/animation nén ở **20Hz** (tiết kiệm băng thông khi đứng yên), trang bị đang cầm/đèn pin/radar theo sự kiện thay đổi, và máu Server-authoritative.  
  * `ChestNetworkSync` & `MoverNetworkSync`: Server xác thực khoảng cách người chơi còn sống (`≤5m` với rương, `≤4m` với cửa/tủ) trước khi đồng bộ trạng thái mở/đóng và vật phẩm rơi.  
  * `EnemySpawnerNetwork` & `EnemyNetworkSync`: Server chạy NavMesh/AI và sinh quái theo `FloorRecipe`; Client nội suy vị trí/trạng thái ở 20Hz và đồng bộ cảm biến nhiều người chơi (radar, nhìn chằm chằm, đèn pin, jumpscare).  
* **FR-12.3 — Vòng lặp Chiến đấu Co-op & Vũ khí (`CombatFloorDirector`,, `ThrowableBomb`):**  
  * Pha màn chơi: `Briefing → Combat → GoToElevator → Victory / GameOver` (thua do hết giờ `TimeOut` hoặc cả đội gục/chết `WipeOut`).  
  * Theo dõi số quái đã diệt/chỉ tiêu, tổng thời gian, `teamCoins` chung, và bảng tổng kết kill từng người. Khi đủ chỉ tiêu mới cho phép bấm thang máy sang tầng kế tiếp.  
  * `ThrowableBomb`: Bom ném đồng bộ mạng 3 cấp độ (`Normal 60` / `Large 95` / `Super 125` sát thương, bán kính `5m`, nổ ngay khi trúng quái hoặc đếm ngược `3s` dưới đất).  
* **FR-12.4 — Sinh tồn: Gục, Hồi sinh & Khán giả (`PlayerSurvivalState`, `PlayerSpectatorController`):**  
  * Khi HP về 0: chuyển sang trạng thái `Downed` (bò, đếm ngược `40s` chảy máu đến chết `Dead`).  
  * Đồng đội còn sống giữ `E` trong `3s` (khoảng cách `≤3m`) để hồi sinh về `50 HP` (tạm dừng đếm ngược chảy máu khi đang hồi sinh, không giới hạn số lần).  
  * Người chơi `Dead` chuyển sang góc nhìn thứ nhất theo dõi đồng đội (`1–4` để đổi người xem, tự chuyển nếu đồng đội đó chết/thoát).  
* **FR-12.5 — Voice Chat 3D theo khoảng cách (`VivoxManager`, `PlayerVoiceSync`):**  
  * Kết nối kênh thoại 3D positional (nghe rõ trong `2m`, nghe được tới `30m`, suy giảm theo khoảng cách) cập nhật vị trí theo camera mỗi frame.  
  * Hỗ trợ phím tắt bật/tắt mic (`Mute`), đồng bộ trạng thái đang nói (`SpeechDetected`) để hiển thị biểu tượng loa và tên người chơi trên đầu nhân vật.

---

## FR-11: Lưu/Tải, Chuyển cảnh, Âm thanh, Cài đặt & Vòng đời Run

**Scripts chính:** `LocalSaveSystem`, `SaveManager`, `GameSceneManager`, `ElevatorTransition`, `AutoStartCutscene`, `TriggerCutscene`, `AudioManager`, `AudioSettingsUI`, `SettingMenuController`, `ControlSettingsUI`, `ElevatorMenuController`, `SeedMenuHandler`, `RunSession`, `GameOverScreen`, `PlayerDeathRespawnHandler`.

* **FR-13.1 — Lưu/Tải cục bộ có mã hóa (`LocalSaveSystem`) & Reset tiến độ (`SaveManager`):**  
  * Lưu tên scene, `MapSeed`, vị trí người chơi và danh sách ID vật phẩm thành file JSON mã hóa AES (`persistentDataPath/gamesave.ter`).  
  * Hỗ trợ Load từ Menu, Quick Load trong game, và chế độ chỉ khôi phục túi đồ (`LoadInventoryOnly`) khi đi thang máy chuyển tầng; tự xóa các `ItemPickup` trùng lặp ngoài scene sau khi tải.  
  * `SaveManager` cho phép reset các khóa tiến độ minigame/xu trong `PlayerPrefs` mà vẫn giữ nguyên cài đặt âm thanh/chuột.  
* **FR-13.2 — Chuyển cảnh, Màn hình Loading, Cutscene & Thang máy:**  
  * `GameSceneManager`: Hiển thị lớp phủ chuyển cảnh fade đen \+ thanh tiến độ, tự chờ `WorldGenerator.IsReady` (tối đa `20s` SP / `60s` MP) trước khi mở màn hình, xử lý hủy an toàn khi rớt mạng trong MP.  
  * `ElevatorTransition`: Ở MP gọi `CombatFloorDirector.RequestElevatorServerRpc()`; ở SP hỗ trợ khóa `InteractionGate`, chuỗi sự cố hỏng thang máy (rung camera `5s`, nhấp nháy đèn, âm thanh báo lỗi), hoặc đóng cửa, tự lưu túi đồ và chuyển cảnh.  
  * Cutscene Timeline: Hỗ trợ tự chạy đầu màn (`AutoStartCutscene`), kích hoạt qua trigger khóa điều khiển người chơi (`TriggerCutscene`), và chuyển cảnh khi kết thúc (`CutsceneFinish`).  
* **FR-13.3 — Hệ thống Âm thanh 6 kênh (`AudioManager`):**  
  * Quản lý 6 kênh độc lập: `Master`, `BGM`, `SFX`, `UI`, `Ambient`, `Voice` (lưu `PlayerPrefs`), pool 20 `AudioSource` (tự mở rộng) cho âm thanh 2D/3D, và `StopVoice()` khi skip thoại.  
* **FR-13.4 — Menu chính, Menu Cài đặt & Tạm dừng (`ElevatorMenuController`, `SettingMenuController`):**  
  * Menu thang máy 3D tương tác bằng raycast chuột (`Play`, `LoadGame`, `Multiplayer`, `Quit`).  
  * Menu cài đặt (`Esc`): điều chỉnh âm thanh 5 thanh trượt, độ nhạy chuột (`1–50`), đồ họa, xác nhận thoát. Ở SP đóng băng `Time.timeScale = 0` khi mở hộp thoại thoát; ở MP **không** đóng băng `Time.timeScale` để tránh đứt đồng bộ server, đồng thời cảnh báo riêng cho Host/Client khi rời phòng.  
* **FR-11.5 — Kết thúc lượt chơi, Game Over & Hồi sinh tại chỗ (`RunEnd/*`):**  
  * `RunSession` ghi nhận kết thúc run 1 lần duy nhất (do chết, thất bại nhiệm vụ, hoặc tín hiệu/cờ) và mở `GameOverScreen` (`Retry` / `Menu`).  
  * Ở Singleplayer, `PlayerDeathRespawnHandler` hỗ trợ **hồi sinh tại chỗ không cần reload scene**: hồi đầy máu \+ `6s` miễn nhiễm sát thương, dịch chuyển về `SpawnPlayer`, xóa cờ thua, reset `ObungaPhaseManager`/boss, và lưu lại trạng thái an toàn.

---

**FR-backend**

## FR-12: Quản lý Tài khoản & Xác thực (Authentication)

**Scripts chính:** `AuthConfig`, `AuthHttpClient`, `AuthManager`, `LoginUI`, `RegisterUI`, `OtpUI`, `EnterEmailUI`, `ResetPasswordUI`, `HomeUI`, `CooldownButton`.

* **FR-01.1 — Cấu hình kết nối Backend động:** Hệ thống đọc `ApiBaseUrl` và `WebsiteUrl` từ file `.env` (tìm tại thư mục hiện tại, thư mục gốc ứng dụng, hoặc `persistentDataPath`), có URL fallback mặc định nếu không tìm thấy.  
* **FR-01.2 — Đăng ký tài khoản (`POST /api/Auth/register`):**  
  * Cho phép người chơi nhập `username`, `email`, `password`, `confirmPassword`.  
  * Validation phía client: không bỏ trống, `username` dài 3–50 ký tự, `password` ≥ 6 ký tự và khớp `confirmPassword`.  
  * Đăng ký thành công sẽ gửi OTP về email và chuyển sang màn hình xác thực OTP (`OtpPurpose.Register`).  
* **FR-01.3 — Xác thực OTP & Gửi lại OTP (`POST /api/Auth/verify-otp`, `/resend-verification-otp`, `/resend-forgot-password-otp`):**  
  * Hỗ trợ 2 mục đích: `register` (kích hoạt tài khoản, trả về JWT `token` \+ thông tin user và tự động đăng nhập) và `reset_password` (trả về `resetToken` để đặt lại mật khẩu).  
  * Yêu cầu mã OTP ≥ 4 ký tự; nút gửi lại OTP có thời gian hồi chiêu **30 giây** (`CooldownButton`).  
* **FR-01.4 — Đăng nhập (`POST /api/Auth/login`):**  
  * Đăng nhập bằng `usernameOrEmail` và `password`.  
  * Nếu tài khoản chưa xác minh (`requiresVerification = true` hoặc lỗi chứa từ khóa xác minh), tự động điều hướng sang màn hình OTP (yêu cầu có địa chỉ email).  
  * Đăng nhập thành công sẽ lưu phiên trong bộ nhớ (`UserId`, `Username`, `Email`, `Token`), tự động khởi tạo & đăng nhập **Unity Services** (`UnityServicesManager`) và **Vivox Voice** (`VivoxManager`), sau đó chuyển sang `Home` hoặc scene `Multiplayer 1`.  
* **FR-01.5 — Quên mật khẩu & Đặt lại mật khẩu (`POST /api/Auth/forgot-password`, `/reset-password`):**  
  * Nhập email (kiểm tra chứa `@`) → nhận OTP → xác thực OTP → nhập mật khẩu mới (≥ 6 ký tự, khớp xác nhận) → quay lại màn hình đăng nhập.  
* **FR-01.6 — Đăng xuất & Màn hình Home (`HomeUI`):**  
  * Hiển thị lời chào theo `Username` (hoặc `Guest`), cho phép mở Store (khi đã đăng nhập), vào Multiplayer, hoặc Đăng xuất (xóa token/session và quay về Login).

---

## FR-13: Cửa hàng & Thanh toán (In-Game Store & PayOS)

**Scripts chính:** `StoreUI`, `PaidItemCard`, `PaidItemModels`, `PaymentModels`.

* **FR-02.1 — Hiển thị danh mục vật phẩm trả phí (`GET /api/paid-items`):**  
  * Tự động tải danh sách vật phẩm (yêu cầu Bearer JWT token), hiển thị tên, ảnh (`Resources/PaidItems/{imageKey}` kèm ảnh fallback), giá theo định dạng `VND`, và trạng thái sở hữu (`Purchased` — khóa nút mua / `Purchase`).  
* **FR-02.2 — Thanh toán qua WebView & PayOS (`POST /api/payments/checkout`):**  
  * Khóa đồng thời chỉ cho phép 1 giao dịch đang xử lý tại một thời điểm (chặn bấm mua thêm hoặc thoát Home).  
  * Mở `WebViewObject` toàn màn hình tới `checkoutUrl`; tự động inject JS để zoom 80%, vô hiệu hóa các nút hủy trên trang web, và bắt phím `Esc` qua scheme `unity://payment/escape`.  
  * Bắt URL callback `/api/payments/return` để đóng WebView và chờ xác nhận webhook.  
* **FR-02.3 — Kiểm tra trạng thái thanh toán (`GET /api/payments/{orderCode}/status`):**  
  * Polling tự động mỗi **2 giây** (timeout tối đa **300 giây**). Khi `status == "Paid"`, đóng WebView, thông báo thành công và tải lại danh mục để cập nhật trạng thái sở hữu.

## Ghi chú Kiến trúc quan trọng cho SDD (Cần lưu ý khi viết tài liệu)

1. **Tồn tại 2 hệ thống Nhiệm vụ song song:**  
   * Hệ thống cũ (`Scripts/Task` — `TER.TaskSystem`): tuyến tính 1 task/lúc, lưu `Current_Task_Order`.  
   * Hệ thống mới (`TMP/TDKHOA/Tasks`): đa nhiệm vụ `Main/Side/Secret`, Journal, Pinning, Waypoints, lưu qua chuyển cảnh.  
   * *Khuyến nghị cho SRS/SDD:* Cần xác định rõ hệ thống nào là bản chính thức trong từng màn chơi (hoặc mô tả `TMP/TDKHOA/Tasks` là hệ thống Mission chính).  
2. **Phụ thuộc Backend bên ngoài (ngoài workspace Unity `Assets/The_Empty_Room`):**  
   * Client gọi trực tiếp 3 nhóm REST API về Backend:  
     * **Auth:** `/api/Auth/*` (register, verify-otp, resend-\*-otp, login, forgot-password, reset-password).  
     * **Store & PayOS:** `/api/paid-items`, `/api/payments/checkout`, `/api/payments/{orderCode}/status`, `/api/payments/return`.  
     * **AI Proxy:** `/api/Pangea/chat` (proxy tới Gemini API).  
   * Nếu dự án có thư mục `BackEnd_Solution` ở thư mục cha (`The-Empty-Room/BackEnd_Solution`), bạn nên kiểm tra thêm các endpoint/database schema ở đó khi viết phần **External Interface Requirements (SRS)** và **Database / API Design (SDD)**.  
3. **Một số điểm stub / chưa hoàn thiện trong code hiện tại:**  
   * `ElevatorMenuController`: nhánh `SinglePlayer` đang bị comment và `StartMultiplayer()` đang là stub.  
   * Một số scene/script lõi vẫn nằm trong thư mục `TMP/NHQ` và `TMP/TDKHOA` (dù thực tế là các module production chính như Multiplayer, Voice, Combat, Missions, NPC, Pangea). Khi vẽ sơ đồ Package/Component trong SDD, nên đặt tên logic theo phân hệ chức năng thay vì chỉ theo tên thư mục `TMP`.

Hazard stare eyes  
batteryItemDeffinition  
`SensoryDevice`   
`doorInteractable`  
`doorAutoCloseZone`

`HazardSpawnImpactPayload`

`BaseSafeZone`

**`CombinationLockPuzzle`**

**`BaseSafeZone`, `PlayerMeleeAttack`,**

`LookFocusController`  
Sample:  
Data structure. One item record contains a stable Id, a display name, a kind, a consumed-on-use mark, an icon, an optional story entry, and an optional pickup subtitle. The kind is one of Loot, Key, Story, PuzzlePiece, or Flashlight. Processing rules. A gate or a tool matches the selected hotbar item by comparing Id. The display name is the text used when a gate tells the player which item is missing. When a gate is passed by the item rather than by a flag, and the item is marked consumed on use, the inventory removes that item. The story entry and the pickup subtitle are optional. An empty reference means that part of the interaction does nothing. Abnormal cases. An empty Id cannot satisfy a tool that requires a specific item. Two assets with the same Id are treated as the same item by every check. Acceptance Criteria: Given a configured ScriptableObject item asset, When inspected in the world, Then immutable metadata (Id, Name, ItemKind, ConsumedOnUse) loads correctly into the inventory catalog. Given a consumable key item, When used on a matching lock interactable, Then the item is successfully consumed from inventory and the target door flag unlocks. nếu theo cấu trúc này thì nên tách phần đồng bộ bên multiplayer ra hay bỏ vào đây

Theo cấu trúc SRS bạn đang dùng, câu trả lời ngắn gọn là: **NÊN TÁCH RIÊNG phần đồng bộ Multiplayer thành một mục riêng (ví dụ `3.X Multiplayer & Synchronization`), KHÔNG nhét vào các mục như `3.4.2 Item Definition`.**

### **Lý do cụ thể**

1. **Riêng với `3.4.2 Item Definition`:** Đây là mục đặc tả **cấu trúc dữ liệu tĩnh (data record)** dùng chung cho cả SP và MP — bản thân nó không có logic đồng bộ mạng. Cách bạn đang viết rất chuẩn ở chỗ tách bạch phạm vi (*"This function specifies only the record those systems consume"*).

   * *(Ghi chú nhỏ: Trong code thực tế, `ItemKind` còn có thêm `ItemAttack` ngoài 5 loại bạn đã liệt kê).*  
2. **Quy tắc chung cho toàn bộ tài liệu SRS theo mẫu của bạn:**

   * **Tách riêng 1 nhóm mục `3.X Multiplayer`** cho các chức năng chỉ có ở chơi mạng và cơ chế đồng bộ cốt lõi (mỗi mục vẫn giữ đúng 7 phần `Function trigger` → `Acceptance Criteria`):  
     * `3.X.1 Lobby & Session Management` (tạo/tìm phòng, cấu hình độ khó/số tầng)  
     * `3.X.2 World, Player & Entity Synchronization` (đồng bộ Seed map, vị trí 20Hz, rương, tủ `MoverNetworkSync`, quái)  
     * `3.X.3 Co-op Combat & Team Economy` (`CombatFloorDirector`, `BaseSafeZone`, `teamCoins`)  
     * `3.X.4 Downed, Revive & Spectator` (gục 40s, hồi sinh 3s, khán giả 1–4)  
     * `3.X.5 Proximity 3D Voice Chat` (Vivox)  
   * **Ở các mục dùng chung SP & MP mà hành vi có khác biệt** (như `CoinPickup`, `ItemPickup`, `ChestInteractable`, `ItemInteractableMover`, `CasinoGame`, `HealthComponent`, `ElevatorTransition`):  
     * **Không** viết chi tiết kỹ thuật (`ServerRpc`, `NetworkVariable`, `20Hz`...) vào SRS — phần đó để sang **SDD**.  
     * Chỉ thêm **1–2 dòng ngắn trong `Processing rules` / `Abnormal cases`** mô tả luật nghiệp vụ ở chế độ mạng \+ tham chiếu chéo sang mục `3.X`, và thêm **1 dòng `Acceptance Criteria`** cho tình huống nhiều người cùng tương tác.

### **Ví dụ ngắn cách chèn quy tắc MP vào một mục dùng chung (như `Coin Pickup`)**

* **Processing rules:**  
  * *(Singleplayer)* Adds the rolled coin amount to local saved balance (`Player_Coins`	).  
  * *(Multiplayer)* Server validates that the player is alive and within valid reach (`≤ 5m`) before adding the amount to the shared team balance and removing the coin for all clients *(see Section 3.X.2)*.  
* **Abnormal cases:**  
  * (MultiplayerIf two players attempt to pick up the same coin simultaneously in Multiplayer, only the first valid request succeeds; the second request is ignored.  
* **Acceptance Criteria:**  
  * *(multiplayer)Given* two alive players within reach of the same coin in Multiplayer, *When* both press Interact at the same time, *Then* the team coin balance increases only once and the coin disappears on all clients.

Bên **SDD**, bạn áp dụng nguyên tắc **“Tách phần nền tảng chung \+ chỉ gắn mục nhỏ `Network Design` ở những module thực sự có đồng bộ mạng”**:

---

### **1\. Tách riêng 1 chương/mục `Multiplayer & Network Architecture` (Khung mạng tổng thể)**

Đặt riêng để tránh viết lặp lại kiến trúc mạng ở từng tính năng. Chương này gồm:

* **Network Topology:** Mô hình Listen-Server (Host-Client) dùng Unity Netcode for GameObjects (NGO) \+ Unity Services Session \+ Vivox 3D Voice.  
* **Authority Matrix (Bảng phân quyền toàn game):** Tóm tắt nhanh đối tượng nào thuộc **Owner** (`PlayerNetworkSync`, `PlayerCharacterAppearance`) và đối tượng nào thuộc **Server** (`HealthComponent`, `MapSyncManager`, `EnemyNetworkSync`, `ChestNetworkSync`, `MoverNetworkSync`, `CoinPickup`, `CombatFloorDirector`).  
* **Core Multiplayer Modules:** Thiết kế chi tiết các module thuần mạng (`SessionManager`, `MapSyncManager`, `PlayerVisibilityController`, `CombatFloorDirector`, `PlayerSurvivalState`, `VivoxManager`).  
* **Network Data Contracts:** Bảng tổng hợp các `NetworkVariable`, `NetworkList`, struct nén (`MovementSyncData`, `EnemySyncState`) và tần suất đồng bộ (`20Hz` vs `OnChange`).

### **2\. Trong phần thiết kế chi tiết từng tính năng (Detailed Design)**

* **Với module thuần dữ liệu / Singleplayer** (như `ItemDefinition`, `PuzzleDefinition`, `StoryInspectUI`, `GoBoard`, `ParkingMiniGame`): **KHÔNG** viết gì về Multiplayer.  
* **Với module dùng chung SP & MP** (như `CoinPickup`, `ItemInteractableMover`, `HealthComponent`, `EnemyBase`, `ChestInteractable`, `ElevatorTransition`):  
  * Chỉ thêm một tiểu mục ngắn **`Network Integration`** (3–5 dòng) nêu đúng 3 ý:  
    1. **Mô hình gắn mạng:** Kế thừa trực tiếp `NetworkBehaviour` (như `CoinPickup`) hay tách qua **lớp cầu nối (Sync Wrapper)** (như `ItemInteractableMover` ↔ `MoverNetworkSync`, `EnemyBase` ↔ `EnemyNetworkSync`).  
    2. **Authority & Validation:** Ai quyết định và kiểm tra điều kiện gì (vd: Server kiểm tra `IsAlive`, khoảng cách `≤ 4m / 5m`, chống spam/double-pickup).  
    3. **Luồng RPC / Sync:** Gọi `ServerRpc` nào, trả về `ClientRpc` hoặc cập nhật `NetworkVariable`/`NetworkList` nào.

### **Ví dụ nhanh cách viết tiểu mục `Network Integration` bên SDD**

* **Ở mục `ItemInteractableMover`:**  
  * *Pattern:* Decoupled Sync Wrapper (`ItemInteractableMover` giữ nguyên thuần MonoBehaviour; `MoverNetworkSync` quản lý đồng bộ mạng).  
  * *Authority:* Server-authoritative qua `NetworkList` lưu danh sách key đang mở.  
  * *Flow:* Client gọi `MoverNetworkSync.RequestToggle` → Server kiểm tra `IsAlive`, `dist <= 4m` và cooldown chuyển động → cập nhật `NetworkList` → mọi Client chạy `ApplyNetworkMotion(open, snap)`.  
* **Ở mục `CoinPickup`:**  
  * *Pattern:* Direct `NetworkBehaviour`.  
  * *Authority:* Server-authoritative.  
  * *Flow:* Client gọi `RequestPickupCoinServerRpc()` → Server kiểm tra `!isPickedOnServer`, `IsAlive`, `dist <= 5m` → quay số xu, cộng `CombatFloorDirector.teamCoins` → gửi `ConfirmCoinPickedClientRpc` cho riêng người nhặt và `NetworkObject.Despawn(true)`.

Cách tách này khớp hoàn toàn với cấu trúc code thực tế của project (`Scripts/` tách riêng với lớp sync ở `TMP/NHQ/Networking/`), giúp SDD gọn, dễ đọc và không bị trùng lặp.

	  
**VỀ PHẦN DIAGRAM**

**Khi vẽ diagram cho các phần dùng chung SP và MP, bạn chỉ cần nhớ 4 nguyên tắc theo từng loại biểu đồ để hình vừa đúng chuẩn UML, vừa không bị rối:**

### **1\. Sequence Diagram (Quan trọng nhất)**

* **Với luồng ngắn (như `CoinPickup`, `ItemInteractableMover`, `HealthComponent`, `ElevatorTransition`):**  
  * **Vẽ chung 1 hình và dùng khung `alt [Singleplayer]` / `[Multiplayer]` ngay tại bước rẽ nhánh.**  
  * **Trong nhánh `[Multiplayer]`, phải tách rõ 2 lifeline `Local Client` và `Server (Host)`, ghi nhãn `<<ServerRpc>>` / `<<ClientRpc>>` hoặc `NetworkVariable` trên mũi tên để thấy rõ ranh giới mạng.**  
* **Với luồng dài (như `WorldGenerator` \+ `MapSyncManager`, hoặc `EnemyBase` \+ `EnemyNetworkSync`):**  
  * **Không nhồi vào 1 hình. Vẽ 1 Sequence gọn cho luồng cốt lõi (SP), rồi vẽ riêng 1 Sequence đồng bộ mạng ở chương Multiplayer.**

### **2\. Class Diagram**

* **Thể hiện đúng 2 kiểu tích hợp mạng của project:**  
  * ***Gắn trực tiếp:*** **Kế thừa `NetworkBehaviour` (vd: `CoinPickup`).**  
  * ***Lớp cầu nối (Sync Wrapper):*** **Class gameplay gốc (`ItemInteractableMover`, `ChestInteractable`, `EnemyBase`, `HealthComponent`) giữ nguyên là `MonoBehaviour`, nối sang lớp đồng bộ (`MoverNetworkSync`, `ChestNetworkSync`, `EnemyNetworkSync`, `PlayerNetworkSync`) bằng quan hệ Association với multiplicity `0..1` (`0` khi chơi SP, `1` khi chơi MP).**  
* **Đặt stereotype `<<NetworkBehaviour>>` hoặc gom các lớp `NetworkSync` vào một package/khung riêng (`Networking`) để người đọc nhận ra ngay phần nào chỉ chạy ở MP.**

### **3\. Use Case Diagram (SRS)**

* **Không vẽ trùng Use Case theo kiểu *"Nhặt xu (SP)"* và *"Nhặt xu (MP)"* — chỉ vẽ 1 Use Case duy nhất nối với actor `Player`.**  
* **Chỉ tách actor `Host Player` / `Client Player` ở nhóm Use Case thuần Multiplayer (Tạo phòng, Cấu hình độ khó/số tầng, Bắt đầu trận, Hồi sinh, Khán giả).**

### **4\. State Machine Diagram**

* **Vẽ chung 1 sơ đồ trạng thái và dùng điều kiện rẽ nhánh (guard condition) `[SP]` / `[MP]` trên mũi tên chuyển trạng thái.**  
* **Ví dụ với vòng đời người chơi khi `HP == 0`:**  
  * **`Alive` —`[HP == 0 && SP]`→ `Dead (GameOver / In-place Respawn)`**  
  * **`Alive` —`[HP == 0 && MP]`→ `Downed (40s)` —`[Revived]`→ `Alive` hoặc —`[BleedOut]`→ `Dead (Spectator)`**

> **Tóm lại: Dùng chung ở Use Case & State (nhờ guard `[SP]/[MP]`), tách rõ ranh giới mạng ở Class (`0..1` Sync Wrapper) và Sequence (`alt` hoặc tách hình với luồng phức tạp).**

