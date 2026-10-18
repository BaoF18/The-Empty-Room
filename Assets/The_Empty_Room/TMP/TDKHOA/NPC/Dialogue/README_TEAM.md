# Hướng dẫn cho thành viên nhóm: tạo dialogue bằng hệ thống có sẵn

Tài liệu này dành cho người tạo nội dung trong Unity. **Không cần sửa C# để thêm lời thoại, lựa chọn hoặc nhánh mới.** Dùng scene/NPC đã cấu hình làm điểm bắt đầu.

Ví dụ xuyên suốt: tạo một cuộc hội thoại mới cho Urania với Kiệt, gồm lời chào và hai lựa chọn. Tên asset có tiền tố `Urania_Intro` để tránh nhầm với nội dung đang dùng.

## 1. Chuẩn bị

- Thực hiện ngoài Play Mode để thay đổi được lưu.
- Dùng NPC và dialogue canvas đã hoạt động trong scene, ví dụ TestMaze.
- Tạo thư mục riêng trong `Assets/The_Empty_Room/TMP/TDKHOA/NPC/Dialogue/<TenNPC>/<TenHoiThoai>/`.
- Nếu dùng ví dụ này, tạo `Urania/Intro/` và bốn thư mục con:

```text
Intro/
├─ Stories/      Lời NPC
├─ Responses/    Item gắn lời NPC và State
├─ Options/      Item chứa chữ trên nút lựa chọn
└─ Nodes/        Các lượt nói và liên kết nhánh
```

Không chỉnh asset hội thoại của thành viên khác chỉ để thử nghiệm. Nếu duplicate asset cũ, đặt lại tên và Id của item; kiểm tra các tham chiếu vì bản sao vẫn có thể dùng chung Story hoặc node với bản gốc.

## 2. Nhớ bốn loại asset

- Story Entry — Dữ liệu cần nhập: Title, Body, Voice tùy chọn; Menu tạo: Create → TER → Story → Story Entry
- Response item — Dữ liệu cần nhập: Id, Story, State; Menu tạo: Create → TER → Items → Item Definition
- Option item — Dữ liệu cần nhập: Id, Display Name; Menu tạo: Create → TER → Items → Item Definition
- Dialogue Node — Dữ liệu cần nhập: Response Item, Choices; Menu tạo: Create → TER → NPC → Dialogue Node

Response và Option dùng **cùng loại Item Definition**, nhưng có vai trò khác nhau:

```text
Node → Response Item → Story.Body: lời NPC
                    → State: animation NPC

Node → Choices → Item.DisplayName: chữ trên button
               → Next Node: lượt nói tiếp theo
```

Không gắn các asset này bằng Add Component. Tạo chúng trong Project rồi kéo vào ô tham chiếu trong Inspector. Không cần thêm item vào inventory của người chơi.

## 3. Tạo lời thoại

Trong **Stories**, tạo ba Story Entry. Đặt Title của cả ba là `Urania`, để Voice trống nếu chưa có âm thanh.

- `Urania_Intro_Story_Start`: Kiệt, cậu cần tôi giúp gì?
- `Urania_Intro_Story_Exit`: Hãy tìm cánh cửa có một vết xước ngang. Nhớ kỹ dấu đó, Kiệt.
- `Urania_Intro_Story_Past`: Đã từng có một người đi cùng tôi. Nhưng người ấy chưa trở lại.

Body không được để trống. Tên NPC trên dialogue UI được lấy từ **NPCInteraction → Speaker Name**, không phải tên file hoặc Title của Story.

## 4. Tạo response item cho mỗi lời thoại

Trong **Responses**, tạo ba Item Definition:

- `Urania_Intro_Response_Start` — Id: `Urania_Intro_Response_Start`; Story: `Urania_Intro_Story_Start`; State: Talking
- `Urania_Intro_Response_Exit` — Id: `Urania_Intro_Response_Exit`; Story: `Urania_Intro_Story_Exit`; State: Talking
- `Urania_Intro_Response_Past` — Id: `Urania_Intro_Response_Past`; Story: `Urania_Intro_Story_Past`; State: Sad

Với mỗi item:

- Display Name: `Urania`.
- Kind: **Story**.
- Consumed On Use: **tắt**.
- Kéo Story Entry tương ứng vào ô **Story**.
- Chọn **State** trên item, không tìm State trên node.

Các State hiện có:

- None: NPC về Idle
- Talking: Chọn ngẫu nhiên một Talking hợp lệ; không có thì về Idle
- Arguing: Animation tranh luận
- Happy: Animation vui
- Sad: Animation buồn
- Angry: Animation giận

Chỉ chọn những animation đã cấu hình trên NPC. Thêm kiểu State hoàn toàn mới sẽ cần người phụ trách code; thêm nội dung dùng các State hiện có thì không cần.

## 5. Tạo chữ trên các button

Trong **Options**, tạo hai Item Definition:

- `Urania_Intro_Option_Exit` — Id: `Urania_Intro_Option_Exit`; Display Name: Lối ra ở đâu?
- `Urania_Intro_Option_Past` — Id: `Urania_Intro_Option_Past`; Display Name: Ai từng ở đây?

Đặt Kind = **Story**, Story = **None**, State = **None**, Consumed On Use = **tắt**.

**Display Name là chữ thực sự trên nút.** Đổi tên file không đổi chữ hiển thị. Viết nhãn ngắn vì button hiện dùng kích thước 150 × 25. Không nhập dấu `< >` quanh câu.

Option không cần Story. Animation chạy theo response item của node đích, không theo State của option.

## 6. Tạo và nối node

Trong **Nodes**, tạo ba Dialogue Node trước:

- `Urania_Intro_Node_Start`: `Urania_Intro_Response_Start`
- `Urania_Intro_Node_Exit`: `Urania_Intro_Response_Exit`
- `Urania_Intro_Node_Past`: `Urania_Intro_Response_Past`

Trên `Urania_Intro_Node_Start`, mở **Choices**, đặt **Size = 2**:

- 0 — Item: `Urania_Intro_Option_Exit`; Next Node: `Urania_Intro_Node_Exit`
- 1 — Item: `Urania_Intro_Option_Past`; Next Node: `Urania_Intro_Node_Past`

Trên hai node còn lại, đặt **Choices → Size = 0**.

```text
Start: “Kiệt, cậu cần tôi giúp gì?”
├─ “Lối ra ở đâu?” → Exit: lời chỉ dẫn
└─ “Ai từng ở đây?” → Past: lời kể về quá khứ
```

Mỗi node tự có nút **Rời hội thoại** sau khi chữ hiện xong. Không thêm lựa chọn Leave vào từng node.

### Thêm cấp nhánh tiếp theo

Để node Exit có thêm câu hỏi:

1. Tạo Story và response item cho câu trả lời mới.
2. Tạo node mới, gắn response item đó.
3. Tạo option item chứa câu hỏi của Kiệt.
4. Thêm một phần tử vào Choices của node Exit.
5. Gắn Item và Next Node mới.

Một option item có thể được dùng ở nhiều node với các Next Node khác nhau. Nhiều lựa chọn có thể dẫn đến cùng một node để dùng chung câu trả lời.

## 7. Gắn cuộc hội thoại vào NPC trong scene

Chọn object có component **NPC Interaction**:

- Speaker Name: `Urania`, hoặc tên NPC đang viết
- Conversation list: ordered `NPCConversationDefinition` assets on `NPCInteraction`
- Dialogue UI: NPCDialogueUI trên canvas của scene
- State Animation: NPCStateAnimation của NPC
- Movement / Face Target: Giữ tham chiếu đã cấu hình cho NPC

Thứ tự trong Conversations quyết định conversation chưa hoàn tất nào được mở tiếp theo. Mỗi conversation tự trỏ tới opening node và revisit node.

Trên một NPC mới hoặc bản sao prefab, kiểm tra các sự kiện trỏ tới đúng component của NPC đó:

- On Happy: NPCStateAnimation.PlayHappy
- On Sad: NPCStateAnimation.PlaySad
- On Angry: NPCStateAnimation.PlayAngry
- On Conversation Ended: NPCStateAnimation.ReturnToIdle

Talking, Arguing và None được code gọi trực tiếp qua State Animation. Animator và Talking States cũng phải được gắn sẵn nếu muốn dùng animation tương ứng.

Với thành viên chỉ làm nội dung, ưu tiên dùng NPC đã hoạt động; không cần xây lại player, canvas, Animator hoặc các button. Hướng dẫn thiết lập đầy đủ nằm trong [README chính](README.md).

## 8. UI và nút rời hội thoại

Trên canvas đã cấu hình, giữ các tham chiếu của NPCDialogueUI: Panel, Name Text, Dialogue Text, Options Root, Option Button Template, Exit Button và Exit Item.

- Option Button Template có thể là template trong scene. Code ẩn nó khi chạy rồi tạo nút từ template.
- Không thêm On Click thủ công cho các lựa chọn.
- Không sửa chữ trên template để thay nội dung nhánh; hãy sửa Display Name của option item.
- Exit Item dùng `LeaveOptionItem`, có Display Name là **Rời hội thoại**.
- ExitButton nằm trong Options Root và được đặt sau các lựa chọn.
- Options hiện sau khi chữ gõ xong; trong lúc gõ chữ chưa có nút rời.
- Node không có Choices vẫn hiển thị lời NPC và nút rời.
- Choice có Next Node trống sẽ **kết thúc ngay khi bấm**, không mở thêm câu trả lời.

Chỉ thay Exit Item hoặc template dùng chung khi đã thống nhất với nhóm vì các hội thoại khác có thể dùng cùng asset.

## 9. Test trước khi bàn giao

Lưu asset và scene, vào Play Mode rồi kiểm tra:

- [ ] Tương tác mở đúng lời thoại đầu tiên.
- [ ] Các nhãn tiếng Việt hiển thị đúng và vừa button.
- [ ] Mỗi lựa chọn mở đúng node đích.
- [ ] State trên response item phát đúng animation.
- [ ] Node cuối vẫn có Rời hội thoại.
- [ ] Rời hội thoại khôi phục điều khiển người chơi.
- [ ] Mở lại đúng conversation tiếp theo theo thứ tự đã cấu hình.
- [ ] Không có lỗi mới trong Console.

Thoát Play Mode trước khi chỉnh asset/scene tiếp. Những thay đổi trên scene trong Play Mode không được giữ khi dừng chạy.

## 10. Lỗi thường gặp

- Không mở được thoại: Conversations, Dialogue UI và các ô UI đã gắn; Opening Node → Response → Story → Body không trống
- Một option không xuất hiện: Item đã gắn, Display Name không trống; node đích có Response Item/Story/Body hợp lệ
- Bấm option đóng ngay: Next Node đang trống
- Button vẫn hiện chữ cũ: Sửa Display Name của đúng option item đang nằm trong Choices
- Tên NPC không đúng: Speaker Name trên NPCInteraction
- Talking không chạy: Response item có State = Talking; State Animation, Animator và Talking States đã cấu hình
- Sad/Happy/Angry không chạy: Kiểm tra event tương ứng và tên state trong Animator
- Button to hơn mong muốn: Template đang được tham chiếu có Layout Element 150 × 25, không phải bản prefab khác vẫn có kích thước cũ
- Chữ Việt thành ô vuông: Font TMP hoặc fallback font phải có glyph tiếng Việt
- Sửa một câu làm nhiều nhánh đổi theo: Các nhánh đang dùng chung Story/response/option; duplicate nếu cần nội dung riêng

## 11. Quy tắc làm việc nhóm

- Đặt tên theo NPC và hội thoại; dùng Id item riêng biệt để dễ quản lý.
- Đổi tên, di chuyển và xóa asset trong Unity; đưa cả file `.meta` vào commit.
- Không xóa asset chỉ vì không thấy nó ở node mở đầu: kiểm tra các nhánh và tham chiếu khác.
- Không sửa asset dùng chung nếu chỉ muốn thay một nhánh.
- Khi bàn giao, ghi rõ **scene thử**, **NPC**, thứ tự **Conversations** và các nhánh đã test.

Hệ thống hiện xử lý lời thoại, lựa chọn và animation. Mở cửa, trao vật phẩm, kiểm tra nhiệm vụ và lưu lựa chọn cần được trao đổi thêm với người phụ trách code.
