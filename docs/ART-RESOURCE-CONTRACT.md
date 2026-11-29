# 图片资源接入规格 v1

当前冻结基线：0.1.44-rc.1（07f51d2）。已有六款基础反派字标与六款小牌背随玩家包交付。英雄徽记制作暂停；不生成占位图，也不扩大运行白名单。

## 每项资源必须提供

沿用 art/villain-logos/manifest.json 与 art/villain-deckbacks/manifest.json 的清单模式：owner（内部身份）、name（审定中文名）、sprite（实际原资源名）、file（相对图稿路径）、width/height（原资源输出尺寸）、sourceSha256、artReview、liveStatus，以及通过后填写的 acceptanceRef。不同用途分别建清单，不能仅靠中文文件名匹配运行对象。

字标采用透明 RGBA PNG；按 alpha≥8 的可见区域裁定边界并保留2像素抗锯齿余量，等比缩放，输出四周至少4像素余量，居中。opticalScale 允许0.5–1.0；每项光学比例经画面验收后冻结。小牌背采用完整方形 PNG，输出尺寸匹配原图集，当前黎明公民512×512，其余五款600×600。不把这些反派尺寸当作未来英雄资源的通用尺寸。

原始图稿尺寸可以不同，输出必须使用实际原资源尺寸。禁止拉伸、猜测英雄 sprite 名称、自动裁掉角色轮廓，或为了接入资源修改规则、数值和控件身份。编译器保存原图SHA256，转换至RGBA、上下翻转后用既有确定性gzip编码。发布时只附运行资源数据，不附生成草稿与维护报告。

## 运行接入与验收

当前只支持已登记的反派 LogoImage 和小牌背 MainImage。新增英雄徽记时，先取得英雄原资源名、尺寸、绑定控件与显示时序证据，再扩展对应白名单和资源编译器；仅把图片放入目录不会自动生效。

接入检查覆盖：身份一致、错误控件不替换、资源缺失／损坏保留原图、同控件切换角色先还原、首次呈现与异步加载、缩略图／大图实际支持范围、读档及回主菜单。保留原RectTransform、材质、颜色和点击行为。离线映射通过与实机视觉通过分别记录；新增资源不继承其他角色的验收结论。

每批新增资源生成独立版本与哈希后再进入玩家包；未完成的英雄徽记不阻塞当前发布候选包的安装验收。


## 0.1.46 英雄图片内部测试扩展（2026-11-29）

用户已恢复英雄美术并要求制作实机接入测试；本节替代上文暂停英雄制作和不扩大白名单的阶段限制。`art/hero-art/manifest.json` 登记12个冻结字标及24张v0.3合成图。原始身份及尺寸来自Hero Logos Atlas提取清单和corefullcards／coresmallcards资源清单。

英雄接入沿用CardView的GetLogoImageSpriteName、LoadCardImage和Image.sprite钩子，保留绑定角色与尺寸验证。相同DeckBack资源名按IsFullCard及原生尺寸选择独立大卡背或缩略图。只替换实际绑定的LogoImage／MainImage；不修改布局、材质、颜色、点击、模型或规则。保留原sprite的pivot、border、pixelsPerUnit；纹理按需加载并共享，上传后释放CPU像素数据。

hero-art.zip是运行数据包，36个RGBA条目逐项懒加载，资源缺失或尺寸异常保留原图。内部诊断通过受限Message级别记录HeroArt命中，兼容0.1.45玩家版不记录Info的日志设置；不改全局日志配置。

276个映射正反例、离线生命周期模型与像素回读都不代表Unity实机通过。所有新英雄资源liveStatus保持pending-user-test。新游戏、局内、大小图、正反面、变体共享资源、3／4／5人布局、读档、主菜单及重启均在本轮待观察范围内。无对应界面入口时记未观察，不由资源存在推定已开放。


## 0.1.46-rc.2 图集加载修订

原版Build 26880829的CardView.LoadCardImage状态机调用SpriteAtlas.GetSprite后向Image.sprite赋值；当时对GetLogoImageSpriteName分支的解读为所属英雄名加Logo；该解读已被下文rc.2实机证据纠正。rc.1仅接受资源原名，无法接入带单一(Clone)后缀的图集实例，且在记录前过滤了这些名称。rc.2只对12项白名单英雄字标识别该后缀，仍核对绑定控件、请求所属英雄及原始尺寸，不放宽卡背规则。实际LoadCardImage入口也注册LogoImage，以覆盖调用顺序差异。

新增84个图集克隆身份正反例及生命周期回归；实机日志增加HERO_LOGO_REQUEST、HERO_LOGO_BOUND和HERO_ART_REJECTED，受256条去重上限约束。用户原日志未记录实际字标Sprite名称，因此克隆后缀是有代码依据的优先修复方向，仍待rc.2实机验证，不能声称已证实全部根因。图片数据、文本、字体和游戏规则未改动。


## rc.2 实机结论与 rc.3 无损体积优化（2026-11-29）

092810-caadd0证据显示实际请求为FanaticCharacterLogo、TheWraithCharacterLogo、UnityCharacterLogo、TempestCharacterLogo、HakaCharacterLogo，均未匹配独立HeroLogo白名单。对Build 26880829的corefullcards／coresmallcards逐项检查，未发现12位英雄的独立CharacterLogo；存在48个完整Character／CharacterBack资源（基础版与FirstAppearance变体各12位、双面）。基础版为1200×2030，FirstAppearance为1448×2048。传承侠、狂信等提取原图中的英文标题已与人物立绘合成，故不能靠名称别名或克隆后缀替换消除。此前将Hero Logos Atlas独立字标视为角色正面字标入口的假设不成立。

用户本轮选择暂缓正面合成。正面英文保留为已知未完成项；未来需另做经审核的整图合成，并验证静态MainImage和CharacterAnimator等实际显示路径。不得把48项资源库存认定为48项已开放界面或全部已观察画面。卡背／缩略图正常仅按用户实际反馈范围登记，不推定所有布局均验收。

rc.3仅优化现有36项运行资源：12张大卡背和12张缩略图经全像素检查alpha均为255，编码为RGB24；12个独立透明字标继续RGBA32。保持全部颜色值、尺寸、方向、母版和构图。ZIP使用Deflate级别9且逐条显式传递压缩级别；读取器同时兼容旧RGBA条目，RGB/RGBA双条目歧义、透明字标错误格式及长度异常均回退原图。现有身份、尺寸、绑定、懒加载、CPU像素释放和切换还原规则保持。

RGB24原始像素字节数不等于实机显存占用：图形后端可能扩展／对齐纹理，实际占用需实机测量。PNG试验仅证明无损磁盘压缩空间；原游戏已导出的ImageConversion接口不含LoadImage，尚未接入PNG运行解码。不能用试验PNG包直接替换hero-art.zip。


## rc.3人工反馈与英雄正面素材准备（2026-11-29）

用户明确反馈rc.3“测试通过”，接受本轮无损资源编码优化；未另附逐英雄、逐布局证据，不将该确认扩展为角色正面中文字标通过。用户恢复英雄正面合成准备，要求优先查找原版未烘焙字标立绘。

现有Core内MainMenu Atlas包含无英文字标的人物插图；已查看的Legacy、Bunker、TheWraith和Unity属于主菜单构图／裁切，不能直接视为角色卡同版净图。卡面整图与动画资源分包。catalog.bin明确列出coreheroanimators_assets_all_627f7e4ccad35cd2ac28c64f631d6d71.bundle及12位英雄正反面CharacterAnimator地址；该包不在此前已提供的Core／Cards采集文件中，尚待取得，不能声称已排除游戏中所有无字立绘。

用户指定：若最终采用正面合成图，独立中文英雄字标不再重复附入发布包。冻结字标母版仍保留在制作与维护材料中；发布构建须同步去掉无消费者的独立字标载荷及读取路径。当前12项独立字标压缩数据约4.69 MiB。核心资源中仍有默认停用的Hero Logo对象及LegacyLogo静态引用，不能只凭一次实机未命中就断言所有用途永久无效；是否有额外动画／UI消费者须随后续接入核验。此决定仅涉及中文英雄字标，不删除原版游戏资源，也不推定反派独立字标可移除。

## rc.4 静态正面接入（2026-11-29）

用户澄清动画是独立显示层，不应阻塞静态角色卡制作；批准局部背景修补＋原图前景回贴＋冻结字标程序合成。12 张基础版正面 v0.1 于本日收到“初审通过”，仅记录美术初审，运行验收仍 pending-user-test。

运行清单改为 12 张 front（1200×2030）＋12 张 deckback＋12 张 thumbnail。独立英雄 Logo 数据及加载路径删除，母版迁入维护清单 frozen-masters.json；反派字标不受影响。基础 front 必须匹配实际请求名、已绑定 MainImage、非 DeckBack 状态及原生尺寸；只接受该白名单上 Unity 单一 (Clone) 后缀。静态 front 在不同 UI 布局沿用相同原生资源时不依赖 IsFullCard，但不接受缩放后的未知纹理尺寸；卡背的大小图判断保持。

不接入 FirstAppearance、CharacterBack 或 CharacterAnimator。新增 front 的身份／尺寸／绑定／旧异步结果／错误角色／克隆后缀正反例；旧独立字标契约保留并标为显式排除。新增前后翻面、对象池切换、组件重绑、损坏与缺失资源回退检查。未改变文本或游戏规则路径，Plugin.cs 修改仅移除英雄 Logo 调用并更新版本诊断。

## rc.5 大卡背 BC1 优化（2026-11-29）

用户指出大卡背低频查看且未来英雄扩展将放大资源体积，明确允许适度牺牲画质。本轮仅将 12 张完整大卡背改为原分辨率 BC1（DXT1），保留原图和冻结字标；12 张静态正面及12张缩略图保持 RGB24 无损，反派资源不变。独立英雄字标继续不打包。

BC1 采用成熟 etcpak 0.9.15 编码，软件解码回查方向、颜色、alpha 和误差。输入必须完全不透明；四像素块填充位于纹理的右侧／上侧，Unity 可见 sprite rect 保持源尺寸，pivot、pixelsPerUnit 和 border 不变。当前 1505×2048 大卡背编码纹理为1508×2048，无 mipmap。运行读取器只允许完整大卡背使用 BC1，核验长度与格式唯一性，显卡不支持或损坏时保留原图。旧 RGB／RGBA 回退格式保留兼容。

本轮压缩效果和显卡上传路径仍需用户实机验证。PNG 母版、压缩数据量、GPU纹理理论块大小与实际进程显存分别记录；不能将原始字节直接当作实测显存。


### 0.1.46 交付基线（2026-11-29）

用户确认 rc.5 验收通过并授权合并及制作玩家发布包。证据见 `coverage/acceptance-closeout-0.1.46.json`；以整批确认关闭四项代表场景，不补造各英雄、布局或交互的逐项观察。玩家包独立使用 PlayerRelease=true 构建，沿用 rc.5 的 hero-art.zip 精确字节，以 `release/hero-art-lock.json` 绑定；字标母版不进入安装包。原有历史技术待办保留。
