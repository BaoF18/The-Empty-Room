# Hướng dẫn xây dựng hội thoại phân nhánh cho NPC Urania

## 1. Mục tiêu

Xây dựng hệ thống hội thoại giữa người chơi **Kiệt** và NPC **Urania**, cho phép người chơi lựa chọn câu trả lời để đi đến những nội dung khác nhau.

Hệ thống sử dụng ScriptableObject để lưu nội dung, tái sử dụng asset và mở rộng hội thoại mà không cần sửa code cho từng nhánh.

Các yêu cầu chính:

- Lời thoại và lựa chọn hiển thị bằng tiếng Việt.
- Mỗi node có thể chứa nhiều lựa chọn dẫn tới các node khác.
- Animation của NPC được xác định bằng **State trên response item**.
- Nút **Rời hội thoại** xuất hiện ở cuối danh sách sau khi chữ hiển thị xong.
- Button có kích thước cố định **150 × 25**.

## 2. Cấu trúc dữ liệu

- `StoryEntryDefinition`: Lưu lời NPC trong `Body`, tiêu đề trong `Title` và âm thanh tùy chọn trong `Voice`
- `ItemDefinition` dùng làm response: Tham chiếu Story Entry và lưu State animation của NPC
- `ItemDefinition` dùng làm option: Cung cấp nhãn button thông qua `Display Name`
- `NPCDialogueNode`: Tham chiếu response item và chứa danh sách Choices
- Choice: Ghép một option item với node đích thông qua `Next Node`

Quan hệ giữa các thành phần:

```text
Dialogue Node
├─ Response Item
│  ├─ Story
│  │  └─ Body → Lời Urania
│  └─ State   → Animation của Urania
└─ Choices
   ├─ Item      → Display Name của button
   └─ Next Node → Node mở khi người chơi chọn
```

**Lưu ý:** State của response item quyết định animation. State trên option item không được dùng để điều khiển NPC. Tên người nói trên UI lấy từ `NPCInteraction → Speaker Name`; đặt trường này thành `Urania`.

## 3. Tổ chức thư mục

```text
TMP/TDKHOA/NPC/Dialogue/Urania/
├─ Nodes/
├─ Responses/
├─ Options/
└─ Stories/
```

Quy tắc đặt tên đề xuất:

- Node: `Node_Memory`
- Response item: `Response_Memory`
- Option item: `Option_AskPast`
- Story Entry: `Story_Memory`

Tên asset mô tả vai trò trong câu chuyện. Nội dung người chơi nhìn thấy được nhập trong **Body** hoặc **Display Name**, không lấy từ tên file.

## 4. Quy trình tạo một nhánh mới

### Bước 1 — Tạo lời thoại NPC

Trong thư mục **Stories**, chọn **Create → TER → Story → Story Entry**.

```text
Tên asset: Story_Memory
Title:     Urania
Body:      Đã từng có một người đi cùng tôi.
           Tôi vẫn chờ, nhưng người ấy chưa trở lại.
Voice:     Để trống nếu chưa có âm thanh
```

### Bước 2 — Tạo response item

Trong thư mục **Responses**, chọn **Create → TER → Items → Item Definition**.

```text
Tên asset:       Response_Memory
Id:              Urania_Memory
Display Name:    Urania
Kind:            Story
Story:           Story_Memory
State:           Sad
Consumed On Use: Tắt
```

### Bước 3 — Tạo node

Trong thư mục **Nodes**, chọn **Create → TER → NPC → Dialogue Node**.

```text
Tên asset:     Node_Memory
Response Item: Response_Memory
```

Node này đại diện cho lượt Urania kể về người từng đi cùng mình.

### Bước 4 — Tạo option item

Trong thư mục **Options**, tạo một Item Definition:

```text
Tên asset:       Option_AskPast
Id:              Urania_AskPast
Display Name:    Ai từng ở đây?
Kind:            Story
Story:           None
State:           None
Consumed On Use: Tắt
```

Nhãn nên ngắn để vừa button, chẳng hạn: **Lối ra ở đâu?**, **Tôi xin lỗi.**, **Cô nói dối!**, **Tôi hiểu rồi.**

### Bước 5 — Nối lựa chọn với node đích

Chọn node nguồn, ví dụ `OpeningNode`, rồi thêm một phần tử vào **Choices**:

```text
Item:      Option_AskPast
Next Node: Node_Memory
```

Khi Kiệt chọn **Ai từng ở đây?**, hệ thống chuyển sang `Node_Memory`. Muốn tiếp tục phân nhánh, thêm Choices vào chính `Node_Memory` theo cách tương tự.

Trên NPC trong scene, thêm các asset vào **NPCInteraction → Conversations** theo đúng thứ tự chạy. Mỗi conversation tự cung cấp `OpeningNode`; gán **Dialogue UI** tới component `NPCDialogueUI` của scene.

## 5. Kịch bản hội thoại mẫu

Danh sách dưới là cấu hình mục tiêu cho cây hội thoại mẫu; dùng để tạo hoặc đối chiếu các asset trong Unity.

- `OpeningNode` — Nội dung Urania: Kiệt, cậu cần tôi giúp gì?; State: Talking
- `Node_Hope` — Nội dung Urania: Cậu vẫn muốn tìm đường ra sao? Tốt quá! Tôi biết một dấu hiệu có thể giúp cậu.; State: Happy
- `Node_Clue` — Nội dung Urania: Hãy tìm cánh cửa có một vết xước ngang. Nhớ kỹ dấu đó, Kiệt.; State: Talking
- `Node_Memory` — Nội dung Urania: Đã từng có một người đi cùng tôi. Tôi vẫn chờ, nhưng người ấy chưa trở lại.; State: Sad
- `Node_Dispute` — Nội dung Urania: Tôi đã nói những gì mình biết. Cậu có thể nghi ngờ, nhưng đừng vội kết tội tôi.; State: Arguing
- `Node_Warning` — Nội dung Urania: Đủ rồi, Kiệt! Nếu cậu không tin tôi, hãy tự tìm câu trả lời.; State: Angry
- `Node_Quiet` — Nội dung Urania: … Cho tôi yên lặng một lát.; State: None

```text
OpeningNode · Talking
│
├─ “Lối ra ở đâu?”
│  └─ Node_Hope · Happy
│     └─ “Tôi nên làm gì?”
│        └─ Node_Clue · Talking
│
├─ “Ai từng ở đây?”
│  └─ Node_Memory · Sad
│     └─ “Tôi rất tiếc.”
│        └─ Node_Quiet · None
│
└─ “Cô giấu gì?”
   └─ Node_Dispute · Arguing
      ├─ “Tôi xin lỗi.”
      │  └─ Node_Quiet · None
      └─ “Cô nói dối!”
         └─ Node_Warning · Angry
            └─ “Tôi hiểu rồi.”
               └─ Node_Quiet · None
```

Các vị trí `Node_Quiet` trong sơ đồ đều dùng **chung một asset**, không cần tạo nhiều bản.

## 6. Cấu hình Choices

- `OpeningNode` — Option item: `Option_AskExit`; Display Name: Lối ra ở đâu?; Next Node: `Node_Hope`
- `OpeningNode` — Option item: `Option_AskPast`; Display Name: Ai từng ở đây?; Next Node: `Node_Memory`
- `OpeningNode` — Option item: `Option_Suspect`; Display Name: Cô giấu gì?; Next Node: `Node_Dispute`
- `Node_Hope` — Option item: `Option_AskNext`; Display Name: Tôi nên làm gì?; Next Node: `Node_Clue`
- `Node_Memory` — Option item: `Option_Condolence`; Display Name: Tôi rất tiếc.; Next Node: `Node_Quiet`
- `Node_Dispute` — Option item: `Option_Apologize`; Display Name: Tôi xin lỗi.; Next Node: `Node_Quiet`
- `Node_Dispute` — Option item: `Option_Accuse`; Display Name: Cô nói dối!; Next Node: `Node_Warning`
- `Node_Warning` — Option item: `Option_Accept`; Display Name: Tôi hiểu rồi.; Next Node: `Node_Quiet`

Đặt **Choices → Size = 0** cho `Node_Clue` và `Node_Quiet`. Đây là các node kết thúc nhánh.

## 7. Thiết lập animation

Trên response item, chọn State phù hợp:

- None: Trở về Idle
- Talking: Chọn ngẫu nhiên một state hợp lệ trong Talking States
- Arguing: Chạy state Arguing
- Happy: Chạy state Happy
- Sad: Chạy state Sad
- Angry: Chạy state Angry

Các state được đặt trực tiếp trong **Base Layer** của `UraniaAnimator`:

```text
Idle
Talking1
Talking2
Talking3
Arguing
Happy
Sad
Angry
```

Trong component **NPC State Animation**, gắn Animator và nhập đúng các tên state. Thêm `Talking1`, `Talking2`, `Talking3` vào **Talking States**. Các tên này là tên state, không phải tên file FBX.

Trên **NPC Interaction**, gắn **State Animation** tới component `NPCStateAnimation`. Giữ các sự kiện:

- On Happy: `NPCStateAnimation.PlayHappy`
- On Sad: `NPCStateAnimation.PlaySad`
- On Angry: `NPCStateAnimation.PlayAngry`
- On Conversation Ended: `NPCStateAnimation.ReturnToIdle`

Talking, Arguing và None được gọi trực tiếp qua tham chiếu State Animation.

Để animation chạy một lần rồi về Idle, tạo transition từ state tương ứng tới `Idle`:

```text
Has Exit Time:       Bật
Exit Time:           1
Fixed Duration:      Bật
Transition Duration: 0.15
Transition Offset:   0
Conditions:          Trống
```

Không cần transition từ Idle tới các state hội thoại vì code gọi trực tiếp bằng `CrossFadeInFixedTime`.

Talking chọn ngẫu nhiên **một lần khi mở response**; có thể chọn trùng animation giữa hai lượt. Nếu không có Talking hợp lệ, NPC trở về Idle.

## 8. Thiết lập giao diện lựa chọn

Hierarchy đề xuất sử dụng template trong scene:

```text
NPCDialogueCanvas        ← Gắn NPCDialogueUI ở đây
└─ DialogueRoot          ← Gắn vào ô Panel
   ├─ DialoguePanel
   │  ├─ NameText
   │  └─ DialogueText
   └─ OptionButtons
      ├─ DialogueOptionButton
      └─ ExitButton
```

`OptionButtons` phải nằm trong vùng giao diện được bật/tắt cùng hội thoại. Component `NPCDialogueUI` nằm trên object luôn active, bên ngoài Panel mà nó điều khiển.

Trên `NPCDialogueUI`, gắn:

- Panel: Object gốc bật/tắt toàn bộ giao diện hội thoại, ví dụ DialogueRoot
- Name Text: TMP hiển thị tên Urania
- Dialogue Text: TMP hiển thị lời thoại
- Options Root: OptionButtons
- Option Button Template: DialogueOptionButton trong Hierarchy
- Exit Button: ExitButton
- Exit Item: LeaveOptionItem

Template có thể bật khi chỉnh sửa để xem bố cục. Khi chạy, script tự ẩn template và tạo các button lựa chọn từ nó. Không cần tự gắn On Click cho các button.

Trên cả **DialogueOptionButton** và **ExitButton**, thiết lập `Layout Element`:

```text
Min Width / Preferred Width:   150
Min Height / Preferred Height: 25
Flexible Width / Height:      0
Ignore Layout:                Tắt
```

Tick bật các trường kích thước. Chỉ đổi RectTransform chưa đủ nếu Layout Element vẫn yêu cầu kích thước lớn hơn.

Trên **OptionButtons**:

- RectTransform: Width = 150; Anchor Min/Max = (0.5, 0); Pivot = (0.5, 0)
- Vertical Layout Group: Child Alignment = Upper Center; Spacing = 10; Control Child Size bật cả hai; Use Child Scale tắt cả hai; Child Force Expand tắt cả hai; Reverse Arrangement tắt
- Content Size Fitter: Horizontal Fit = Unconstrained; Vertical Fit = Preferred Size

Điều chỉnh Pos X/Y theo bố cục. Với Pivot Y bằng 0, đáy danh sách cố định và chiều cao tăng lên trên. Không đặt chiều cao container cố định.

```text
┌───────────────────────┐
│ Lựa chọn thứ nhất     │
│ Lựa chọn tiếp theo    │
│ Rời hội thoại         │
└───────────────────────┘ ← Đáy cố định
```

TMP Text con của mỗi button nên stretch theo button, có lề ngang nhỏ và font đủ đọc. Với nút 150 × 25, ưu tiên nhãn ngắn và kiểm tra dấu tiếng Việt. Nếu danh sách dài vượt vùng hội thoại, dùng vùng cuộn thay vì thu nhỏ button.

## 9. Cách hoạt động của nút Rời hội thoại

Chọn `LeaveOptionItem`, đặt **Display Name** thành:

```text
Rời hội thoại
```

Không thêm nút này vào Choices của từng node. UI tự hiển thị nó cuối danh sách khi hiệu ứng gõ chữ hoàn tất. ExitButton nằm trong OptionButtons để cùng ẩn trong lúc gõ chữ.

- Node có Choices trống: Hiện lời NPC, sau đó chỉ còn Rời hội thoại
- Choice có Next Node trống: Bấm choice đó sẽ kết thúc ngay

Khi kết thúc, hệ thống đóng UI và khôi phục điều khiển người chơi. Lần tương tác sau chọn conversation đầu tiên chưa hoàn tất theo thứ tự trong **Conversations**; sau khi đã phát trigger hoặc completion signal, dùng `RevisitNode` của conversation đó.

## 10. Tái sử dụng và quản lý asset

Có thể tái sử dụng:

- Một Story Entry ở nhiều response item.
- Một option item ở nhiều Choices với các Next Node khác nhau.
- Một node kết thúc như `Node_Quiet` cho nhiều nhánh.

Khi sửa asset dùng chung, mọi nơi tham chiếu asset đó sẽ nhận thay đổi. Nếu cần nội dung hoặc State riêng, tạo asset riêng.

Đổi tên asset trong **Project của Unity** để giữ liên kết. Trước khi xóa, kiểm tra node, item hoặc prefab nào còn tham chiếu đến nó. Item dùng cho hội thoại không cần nằm trong inventory của Kiệt.

## 11. Kiểm tra hoàn thành

- Tương tác với Urania: Mở OpeningNode và khóa điều khiển người chơi
- Chọn nhánh hỏi lối ra: Talking → Happy → Talking
- Chọn nhánh hỏi quá khứ: Talking → Sad → Idle
- Chọn nhánh nghi ngờ rồi xin lỗi: Arguing → Idle
- Chọn nhánh buộc tội: Arguing → Angry → Idle
- Đến node không có Choices: Vẫn có Rời hội thoại
- Thay đổi số lựa chọn: Button giữ kích thước 150 × 25, đáy danh sách cố định
- Đóng rồi mở lại: Bắt đầu lại tại OpeningNode
- Kiểm tra tiếng Việt: Dấu hiển thị đúng, nhãn không bị cắt
- Talking States trống: Về Idle
- Tắt canvas giữa cuộc hội thoại: Điều khiển người chơi được khôi phục
- Có Voice clip: Đổi node hoặc đóng thoại sẽ dừng âm thanh trước đó

Báo cáo này mô tả việc phân nhánh **nội dung, lựa chọn và animation**. Những kết quả gameplay như mở cửa, nhận vật phẩm hoặc lưu quyết định của Kiệt cần được triển khai thêm.

<!-- Huong dan cu, giu lai de tham khao.
# NPC dialogue assets

The Urania prefab starts at `OpeningNode`. The existing dialogue has been copied into reusable Story Entry and Item Definition assets. Its three options lead to Happy, Sad, and Angry response nodes. Each response remains visible until Leave is selected.

## Author a conversation

1. Create a **TER > Story > Story Entry** asset. Put the NPC response in **Body**, with an optional **Voice** clip.
2. Create a **TER > Items > Item Definition** asset. Set a unique **Id**, set **Kind** to Story, and assign the story asset to **Story**. Existing suitable items can be reused.
3. Create a **TER > NPC > Dialogue Node** asset. Assign the item to **Response Item** and optionally choose an **Emotion**.
4. For each player option, reuse or create an Item Definition whose **Display Name** is the button label. Option items do not need a Story reference.
5. Add elements to the node's **Choices**. Set each **Item** to the option-label item and **Next Node** to the response it should open. An empty Next Node ends the conversation immediately when clicked.
6. Add the conversation asset to **NPCInteraction > Conversations** on the NPC in the desired sequence. The scene instance still needs its **Dialogue UI** reference.

A node with no choices is a final response. The separate Leave button stays available after its text finishes appearing. Its label comes from **NPCDialogueUI > Exit Item** (the migrated prefab uses `LeaveOptionItem`). To add another level, add choices to any response node. Reusing the same option item with different Next Node references is supported.

Nodes and items are shared definitions; each conversation supplies its opening and revisit nodes. No inventory pickup or item consumption is needed. Missing response text prevents opening that node; incomplete choices are omitted from the UI.

## UI setup

The existing Happy button becomes the hidden **Option Button Template** through serialized-field migration. Its TMP label and styling are reused for dynamically generated buttons. The old Sad and Angry buttons are hidden; the existing Leave button is reused. The existing Vertical Layout Group arranges the choices. For many options or long labels, enlarge the options area or place it in a ScrollRect in the prefab.

The old fixed text and fixed-emotion handler/UI implementation are retained in code comments. The old serialized dialogue fields in the Urania prefab are retained but no longer read.

## Play Mode checks

- Open TestMaze, talk to Urania, and select each option. Check its response and emotion, then Leave and confirm movement/camera controls return.
- Add a second-level choice, follow it, then reopen the conversation and confirm it starts at OpeningNode.
- Reuse one option item in two nodes with different destinations. Editing Display Name should update both buttons.
- Test an option with no Next Node and a final node with no choices. Both must allow the conversation to finish.
- Disable the dialogue canvas during a conversation and check that player controls are released. If a Voice clip is assigned, check that changing nodes or closing stops the previous clip.

The scripts and asset references can be checked outside Unity; visual layout, animation, input, and audio still require Play Mode verification.

-->
