# P5 內容擴量

**出口條件**：≥ 60 條進化線（≥ 180 隻）、≥ 150 主動技、≥ 60 被動技、關係表連通；屬性/地區分布平均；通過平衡試玩。
讀：`../design/creature-concept-pipeline.md`、`../design/creatures.md`
**開工前需定案**：無（Q-T3 的 3D 工具選型已移交其他專案）

| ID | 項目 | 驗收條件 | 狀態 |
|---|---|---|---|
| P5-01 | 批次 prompt 模板 `../cosmos_chimera_forge` 與配額矩陣 | 模板產出可直接通過 schema | ✅ |
| P5-02 | 文化原型考據庫（各地區、敏感度標記） | 每地區 ≥ 15 原型 | ✅ |
| P5-03 | 宙獸批次初稿（每批 20–50） | 每批通過驗證工具 | 🟦 |
| ~~P5-04~~ | ~~概念圖 prompt 與美術生產~~（2026-12-15 `POLICY-3D-PIPELINE-20261215` 正式退役移除：宙獸／招式一律走 prompt-to-3D、角色一律走 AI Blender 視覺繪製 3D，停用宙獸概念圖與 image-to-3D 路線） | 已退役移除 | ✅ |
| P5-05 | 主動技/被動技批次 | 無重複效果、平衡在範圍內 | ⬜ |
| P5-06 | 關係表建議與連通性分析 | 每隻至少 2 條邊；無孤島 | ✅ |
| P5-07 | 數值平衡模擬（自動對戰 Monte Carlo） | 屬性勝率差 < 10% | 🟦 |
| P5-08 | 全資料集一致性掃描 | 命名/設定無矛盾報告 | ✅ |
| P5-09 | 美術交付驗收工具：檢查 `Art/_incoming/<task_id>/manifest.json`、命名、尺寸，搬入 `Assets/_Project/Art/` | 不合規交付有清楚報告；合規者一鍵搬移 | ✅ |
| P5-10 | 地形試煉 BOSS 新物種：10 條專屬進化線（幼年／少年／成年＋超載，依星球階層出同階型態；少年起持該屬性 `immune_<地形>`；初稿 01 `Data/_incoming/p5-10-trial-bosses-draft-01/` 為舊「單一成年」規格，需重出 draft-02 補幼年／少年，規格 [trainer-battles.md#地形試煉](../design/trainer-battles.md#地形試煉)） | `validate-data` 0 error；10 地形各 1 線；每線三階、少年起持免疫 | 🟦 |
| P5-11 | 神獸與三星專精物種批次轉正（`Data/_incoming/p5-11-mythic-beasts-draft-01/`、`p5-12-three-star-specialists-draft-01/`）：審核並轉入正式 `Data/_catalog/`，補齊三語文案、演化／關係邊與平衡驗證 | `validate-data` 0 error；關係網連通性與 `P5-07` 平衡模擬通過 | ⬜ |
| P5-12 | 黑洞黨反派線與 60 素人戰鬥家整合（[forge-handoff.md](../forge-handoff.md)、`Data/_incoming/p5-13-black-hole-19lines/`、`Data/_incoming/pa26/`）：19 條反派宙獸線＋22 招 VFX＋`PA-26` 轉正；40 黑洞黨隊員＋5 領導／主席＋60 素人戰鬥家接入世界遭遇與雙打對戰（Unity 表現層表 `VillainPresentationTable.asset`、領導制服／別名與遭遇預熱已接線） | `validate-data` 0 error；領導／反派遭遇 PlayMode 通過；資產交付後接線表現層表 | 🟦 |
| P5-13 | Forge 全目錄 130 線補齊與審計收尾（`P5-14-CATALOG-130-AND-LOCOMOTION`、`line_metal_anvil_rhino`、`AUD-05` `line_shadow_needlebat`）：剩餘交付目錄轉入 `Data/_catalog/` 並同步三語與動作表（Unity 131 線／524 型態／3 握持動作表 `CreatureAnimTable.asset`、前綴 clip 解析與 7+2 Socket 查詢已接線） | 全目錄 130 線 `validate-data` 0 error；與 Drive `GAME_SYNC_HANDOFF.md` 對齊 | 🟦 |
