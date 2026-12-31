# Project Development Policy

- **Core Principle:** Understand → Reuse → Extend → Integrate → Verify
- **Priorities:** Correctness → Existing functionality → Compatibility → Performance → Maintainability → Minimal changes
- **Scope:** Apply Unity-specific rules only to Unity-related files. For `BackEnd_Solution`, apply general code quality, performance, compatibility, and regression rules without Unity-specific constraints.

## 1. Existing Code First
- Inspect only relevant files and direct dependencies first; expand search only when necessary and avoid repeatedly scanning the entire project for small tasks.
- Reuse and extend existing systems; avoid duplicate managers, services, and parallel implementations.
- Preserve existing functionality and compatibility.

## 2. Performance
- Assess relevant CPU, GPU, RAM, GC Alloc, and algorithmic complexity risks.
- Pay attention to per-frame operations, allocations, object lifecycle, and shader costs where applicable.
- Never claim measured performance improvements without actual profiling evidence.

## 3. Regression Prevention
- Identify affected callers, dependencies, APIs, and serialized references before editing.
- Protect existing data and, for Unity files, Scenes, Prefabs, Inspector references, and GUIDs.
- Do not silently remove or replace existing functionality.

## 4. Controlled Changes
- Proceed directly on small, low-risk changes within approved scope; present a concise implementation plan before editing for high-risk or multi-system changes.
- Modify only files required by the task; avoid unrelated refactoring and unnecessary new abstractions.
- Never discard pre-existing user changes.
- Require explicit approval for destructive operations and architectural replacements.

## 5. Verification
- Check compilation, references, relevant execution paths, and edge cases.
- Run tests or builds when available.
- Distinguish verified results, potential risks, and unverified assumptions.
- Never claim tests or profiling were performed if they were not.

## 6. Response Efficiency
- Focus on implementation and technical findings; keep responses concise.
- Avoid unnecessary explanations and repeated context.
- Report only relevant changes, risks, verification, and unresolved issues.

## 7. TERMINAL COMMAND APPROVAL COMMUNICATION
- Before requesting permission to execute any terminal command, explain it in simple Vietnamese (never assume PowerShell or terminal syntax familiarity) using 4 points:
  1. **Mục đích:** Lệnh dùng để làm gì?
  2. **Phạm vi:** Đọc hoặc tác động đến những file, thư mục hoặc tài nguyên nào?
  3. **An toàn:** Phân loại rõ là chỉ đọc, sửa file, chạy build, thay đổi Git hay truy cập tài nguyên bên ngoài.
  4. **Rủi ro:** Hậu quả hoặc tác dụng phụ có thể xảy ra.
- Never request approval without explaining the command first.
- Prefer small, targeted commands over large bundled ones.
- Explain potentially destructive operations especially carefully.

## 8. Code Comments
- When creating or modifying code files, always write any added or updated code comments in clear, concise, professional English.
- Avoid unnecessary comments and do not rewrite unrelated existing comments outside the task scope.

## 9. UML 2 & Visual Paradigm Diagrams
- When auditing or updating an existing diagram, reference the old diagram only to compare business logic against the live codebase; discard non-standard or optional legacy visual elements instead of preserving them.
- Strictly follow standard UML 2 and Visual Paradigm notation (e.g., Initial/Final nodes, empty Decision diamonds with `[guard]` on outgoing edges, single-direction open arrows for Activity/State/Screen flows).
- Omit non-mandatory elements (such as Mermaid-style grouping boxes or optional `<<screen>>`/`<<modal>>` stereotypes on Screen Flow diagrams) unless explicitly requested.
- Keep diagram node labels concise (short screen, state, or symbol names only); keep detailed explanations in SDD tables rather than inside diagram boxes.
- For `.drawio` files, avoid hardcoding Light-Mode fills (`#FFFFFF`, `#F8FAFC`) or mismatched text/line colors; use theme-adaptive defaults (`fillColor=none` for frames and `labelBackgroundColor=default`) so diagrams remain readable in both Dark Mode and PNG exports.
