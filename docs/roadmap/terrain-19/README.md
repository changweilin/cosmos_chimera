# 19 岩洞外圍

石林以灰藍的背陰岩壁和暖色石灰岩分出明暗。溪床邊緣和岩壁滲水處有斷續的鈣華，緩坡苔床沿用星球的季節色。積水加深溝紋，斜看時映出水色。晶礦星的輻射塵在沉積處帶出黃綠色，遇雨減弱。風會吹薄裸露處的沙、雪與火山灰。

## 同鏡位對照

每張由左至右依序為近景關閉／開啟地表上色、反向遠景關閉／開啟、清晨、黃昏、午夜。關閉上色使用全域開關，會一併停用周圍地貌的專項上色。近景後退 8 m、升高 6 m，遠景後退 32 m、升高 29 m。測試角色以膠囊顯示。

有季節的星球由上至下為春、夏、秋、冬。熔岩星、鋼鐵星為固定氣候。冰晶星的六個地貌名額由峽灣與寒帶地貌占滿，搖籃星固定種子沒有岩洞外圍。

## 天氣矩陣

每列 16 格，左上角為 0。低位至高位依序是雲、霧、風、雨、雪、沙、雷、熱。熔岩星另加火山灰，晶礦星另加輻射塵，兩者的第 256 格是單獨異象，第 265 格加上厚雲和雨。末八列或九列依序取樣每項的 16 個強度，詳見[強度與地面覆蓋流程](../terrain-13/README.md#天氣與覆蓋)。每格檢查天氣和材質輸入，雲量會限制降水。未窮舉連續強度、等待粒子穩定或追蹤隨機塵捲風。

Unity 6000.3.28f1 圖形模式，半徑 640 m。設定 `COSMIMERA_CAPTURE=cave-all`，清除 `COSMIMERA_CAPTURE_PLANET`，執行 PlayMode [LandformCaptureTests](../../../Assets/_Project/Bootstrap/Tests/PlayMode/LandformCaptureTests.cs)。原始 PNG 存於 `Logs/`。

河道取景在多顆星球會被水面或熔岩遮住，溪岸細節可看晶礦星。部分岩坡遠景也可見白環。風暴星與翠綠星春季河道遠景的白環在關閉和開啟地表上色時都存在。[岩坡補拍](#岩坡補拍)另列乾地對照。

| 星球 | 種子／地貌序號 | 近遠景與日照 | 天氣矩陣 |
|---|---|---|---|
| 疾風星 | 21／#5 | [對照](gale.jpg) | [春](gale-Spring.jpg)、[夏](gale-Summer.jpg)、[秋](gale-Autumn.jpg)、[冬](gale-Winter.jpg) |
| 熔岩星 | 2／#5 | [對照](lava.jpg) | [無季節](lava-fixed.jpg) |
| 鋼鐵星 | 32／#2 | [對照](metal.jpg) | [無季節](metal-fixed.jpg) |
| 晶礦星 | 3／#3 | [對照](mineral.jpg) | [春](mineral-Spring.jpg)、[夏](mineral-Summer.jpg)、[秋](mineral-Autumn.jpg)、[冬](mineral-Winter.jpg) |
| 海洋星 | 2／#5 | [對照](ocean.jpg) | [春](ocean-Spring.jpg)、[夏](ocean-Summer.jpg)、[秋](ocean-Autumn.jpg)、[冬](ocean-Winter.jpg) |
| 日耀星 | 5／#5 | [對照](radiant.jpg) | [春](radiant-Spring.jpg)、[夏](radiant-Summer.jpg)、[秋](radiant-Autumn.jpg)、[冬](radiant-Winter.jpg) |
| 風暴星 | 14／#4 | [對照](storm.jpg) | [春](storm-Spring.jpg)、[夏](storm-Summer.jpg)、[秋](storm-Autumn.jpg)、[冬](storm-Winter.jpg) |
| 晨昏星 | 16／#5 | [對照](twilight.jpg) | [春](twilight-Spring.jpg)、[夏](twilight-Summer.jpg)、[秋](twilight-Autumn.jpg)、[冬](twilight-Winter.jpg) |
| 翠綠星 | 14／#4 | [對照](verdant.jpg) | [春](verdant-Spring.jpg)、[夏](verdant-Summer.jpg)、[秋](verdant-Autumn.jpg)、[冬](verdant-Winter.jpg) |

共 8,960 組開關、3,920 格強度取樣。

## 地面累積與消退

| 天氣 | 作用中 | 停止後 |
|---|---:|---:|
| VolcanicAsh | 60.0% | 39.2% |
| Rain | 17.2% | 0.4% |
| Sandstorm | 17.6% | 3.6% |
| Blizzard | 38.0% | 17.6% |

![依表格順序，左為作用中，右為停止後](cover.jpg)

## 岩坡補拍

同種子另以 `COSMIMERA_CAPTURE=cave-rock` 取景，沿地貌中心向外尋找高於振幅 27% 的乾坡。七個有季節的星球採夏季，其餘沿用固定氣候。每張先看近景和反向遠景的上色前後，再看清晨、黃昏、午夜。

| 星球 | 岩坡與日照 | 天氣矩陣 |
|---|---|---|
| 疾風星 | [對照](gale-rock.jpg) | [矩陣](gale-rock-matrix.jpg) |
| 熔岩星 | [對照](lava-rock.jpg) | [矩陣](lava-rock-matrix.jpg) |
| 鋼鐵星 | [對照](metal-rock.jpg) | [矩陣](metal-rock-matrix.jpg) |
| 晶礦星 | [對照](mineral-rock.jpg) | [矩陣](mineral-rock-matrix.jpg) |
| 海洋星 | [對照](ocean-rock.jpg) | [矩陣](ocean-rock-matrix.jpg) |
| 日耀星 | [對照](radiant-rock.jpg) | [矩陣](radiant-rock-matrix.jpg) |
| 風暴星 | [對照](storm-rock.jpg) | [矩陣](storm-rock-matrix.jpg) |
| 晨昏星 | [對照](twilight-rock.jpg) | [矩陣](twilight-rock-matrix.jpg) |
| 翠綠星 | [對照](verdant-rock.jpg) | [矩陣](verdant-rock-matrix.jpg) |

岩坡另測 2,816 組開關和 1,184 格強度。合計 39 組場景與鏡位，11,776 組開關、5,104 格強度取樣。熔岩星岩坡的降灰覆蓋率由 60.0% 降到 39.2%。

![左為降灰，右為停止後](ash.jpg)
