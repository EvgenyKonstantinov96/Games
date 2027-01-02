# Asset sources

| Files | Source | Usage |
| --- | --- | --- |
| `Assets/Resources/UI/chronicle.png` | Twelve original illustrations made for this project with OpenAI Image Generation. | Chapters, radio conversations and epilogue. Offline previews in `docs/audit/signal/` use the game artwork and fonts. |
| `Assets/Resources/ProductionArt/Floor17.png` | Original cutaway of Floor 17 created with OpenAI Image Generation for this project using the user-provided shelter reference. | Fixed view of the shelter. The game adds the animated characters, contact shadows, souvenirs and room lighting. |
| `Assets/Resources/Audio/RadioMax0…10.ogg`, `RadioEva0…10.ogg` | Original Russian dialogue with two fictional voices generated using OpenAI Sound. Selected takes, edited pauses, de-essing and level matching, encoded as mono 32 kHz Vorbis with FFmpeg. | Ten field lines per sibling and the first dialogue. Current dialogue and instructions for review are in docs/audit/EMOTION_RU.md. The skyline montage is from a previous revision. |
| `track_checkpoint.obj`, `track_rescue_aircraft.obj`, `track_rescue_rotor.obj` | Original geometry created in Tools/Art/build_checkpoint.py and build_rescue_aircraft.py. Uses the existing TrackPropAtlas. | Checkpoint lighting and the downed helicopter event. |
| `Assets/Resources/UI/tool_3.png` … `tool_12.png` | Original 3D models and transparent renders made in Blender 4.3.2 by `Tools/Art/render_tools.py`. | Shelter, loadout and in-run item buttons. |
| Extended `Assets/Resources/ProductionArt/TrackGateLabels.png` | Ten new cells drawn by `Tools/Art/build_track_props.py` using the existing gate atlas font and licence. | Six base and ten tactical gate signs. |
| `Assets/Resources/ProductionArt/*.fbx` | Original Zombie Survival Run gear and motion. Base body topology, morphs and remapped [vertex weights](https://github.com/makehumancommunity/makehuman/blob/a8bc2d54ff0ac92e78ff71431b1023eda42bf482/makehuman/data/rigs/default_weights.mhw) from [MakeHuman Community](https://github.com/makehumancommunity/makehuman/blob/a8bc2d54ff0ac92e78ff71431b1023eda42bf482/LICENSE.md) under CC0 1.0. Adapted `shoes02`, `shoes05`, `male_casualsuit01`–`05`, `female_casualsuit01`, `short01`, `ponytail01`, `eyes/low-poly` and `teeth_base` from the [CC0 MakeHuman system assets](https://www.makehumancommunity.org/assets/assetpacks/makehuman_system_assets.html). | Fitted, reweighted and reduced meshes, three distance levels per model and rigged poses shipped in the game. |
| `CharacterAtlas.png` | Original gear tiles and adapted CC0 skin, footwear, garment, hair and eye textures from the [MakeHuman system assets](https://www.makehumancommunity.org/assets/assetpacks/makehuman_system_assets.html). Source UV aligned wear, skin scars, infected discoloration and hair pigment/compositing authored in `Tools/Art/character_surface_detail.py` and packed by `build_textures.py`. | Shared 2048×2048 texture for the nine figures; each hero has a dedicated 768×768 skin region. Existing CC0 source textures and UVs retained; no additional third-party assets. |
| Sewn insignia in `CharacterAtlas.png` slots 46–48 | Original hazard, scout chevrons and security shield drawn in `Tools/Art/build_textures.py`. | Fitted sleeve/chest patches on the shipped skinned models; no extra material. |
| Closed knee shells, calf bindings, straps, fitted thigh reinforcements, rear belt pouches, crossed boot lacing, fitted jacket tailoring, scalp detail and ponytail skinning in `Max.fbx` / `Eva.fbx` | Original additions authored in `Tools/Art/tactical_wardrobe.py`, `survivor_clothing.py`, `makehuman_body.py` and `build_characters.py`, fitted to the same CC0 base and adapted CC0 garments/hair. | Additional equipment and tailoring detail within the existing shared material and three LODs. |
| Boot treads, heel guards, wrist gear, infected limb details and animated lower jaws | Original geometry and rig work in `Tools/Art/field_finish.py`, `infected_detail.py` and the character builder. Lower teeth, gums and facial weights adapted from the same MakeHuman CC0 source pack as above. | Existing atlas and production FBXs. No new asset dependencies. |
| Contoured security vest, rounded shoulder shells, torn overall bib, curved boss growths, anatomical scar tissue and fitted chest fissures | Original additions authored in `Tools/Art/infected_detail.py`, `infected_surface.py` and `build_characters.py`, sampled/fitted to the same CC0 body surface with its source skinning. | Revised infected silhouettes, fitted wounds and growths with the existing atlas and three LODs. |
| `CharacterAtlas_normal.png`, `CharacterAtlas_emission.png`, `CharacterAtlas_surface.png` | Maps prepared in `Tools/Art/build_textures.py` and `character_surface_detail.py`; includes adapted CC0 garment normal and ambient occlusion maps from the same MakeHuman system pack. Original normal detail, material masks and emission authored in those helpers. | Shared registered surface detail, metallic/smoothness and masked boss emission; garment wear follows source UV seams and anatomical joint positions. |
| `ParticleSoft.png` | Original maps authored in `Tools/Art/build_textures.py`. | Shipped in the game source. |
| `Highway.png`, `Highway_normal.png`, `Highway_surface.png`, `RoadReflection.png` | Original road, worn paint, drains and registered surface maps authored in `Tools/Art/build_highway.py`. | Shared bridge material. |
| `Horizon.jpg`, `Tools/Art/Sources/asphalt_aggregate.jpg` | OpenAI ImageGen assets from original prompts for this game. | The first chapter uses the new skyline. The source aggregate is baked into the existing Highway colour and normal textures by `Tools/Art/build_highway.py`. |
| `docs/design/target-character-sheet.png` | Original OpenAI ImageGen output prepared for the game's target design. | Artistic reference sheet; not a screenshot or a render of the shipped models. |
| `Horizon_Industrial.jpg`, `Horizon_Evacuation.jpg`, `UI/campaign_cover_*.png` | Color grades and crops of the project's existing skyline and portrait artwork, prepared in `Tools/Art/build_campaign_art.py`. | Chapter atmosphere and campaign menu. |
| `track_chapter_*.obj` | Original work authored in `Tools/Art/build_chapter_props.py`. | Three roadside landmarks. |
| `zsr_city_*.obj`, `city_facades.png`, `city_facades_emission.png`, `city_facades_normal.png`, `city_facades_surface.png` | Original facade geometry and textures authored in `Tools/Art/build_city_meshes.py` and `build_city_facades.py`. | Street buildings and background city layers; generated normals and per-surface metallic/smoothness maps. |
| `track_*.obj`, `TrackPropAtlas.png` | Original sedan and wagon bodies, wheels, guardrail, barrier details and weathering in `Tools/Art/build_track_props.py`. Other meshes adapt the existing Lux props. | Shared finish for obstacles, guardrails and gate pylons. |
| `TrackPropAtlas_normal.png`, `TrackPropAtlas_surface.png` | Original normal and metallic/smoothness maps authored in `Tools/Art/build_track_props.py`, registered to the existing original track atlas; no third-party texture sources. | Shared 512×512 surface maps for obstacles, guardrails and gate pylons. |
| `salvage_token.obj`, `SalvageToken.png`, `SalvageToken_normal.png` | Original brass token, beacon stamp and relief maps authored in `Tools/Art/build_salvage_token.py`. | Collectible currency. |
| `TrackGateLabels.png` | Original sign artwork rasterized with DejaVu Sans Condensed Bold under the [DejaVu font license](https://dejavu-fonts.github.io/License.html). | Six bonus labels. The repository includes the atlas image. |
| `Assets/Resources/UI/ZSRMenuFont.ttf` | Unmodified DejaVu Sans Condensed. [Font license](docs/design/DejaVu-LICENSE.txt). | Bundled game interface font with Cyrillic coverage. |
| `Assets/Resources/UI/ZSRButtonFont.ttf` | Subset of DejaVu Sans Condensed Bold, including Cyrillic and UI symbols. [Font license](docs/design/DejaVu-LICENSE.txt). | Bundled button captions. |
| `Assets/Resources/UI/btn_*.png`, `Assets/Resources/UI/panel.png` | Original rounded surfaces authored in `Tools/Art/build_menu_art.py`. | Nine-slice menu panels and buttons. |
| `Tools/Art/Source/survivors-menu.png`, `Assets/Resources/UI/survivors_cover.png`, `hero_*.png`, `dialogue_face_*.png` | Original OpenAI ImageGen output for this game, cropped in `Tools/Art/build_production_menu_art.py`. | Menu illustration and pre-run dialogue avatars; the source image is included for reproducibility. |
| `Assets/Resources/UI/menu_symbols.png` | Original field-kit and navigation pictograms drawn in `Tools/Art/build_menu_art.py`. | Shared transparent canvas atlas. |
| `lux_weapon_rifle.obj`, `lux_weapon_rifle_steel.obj` | Original game meshes authored in `Tools/Art/build_rifle.py`. | Two shared materials, existing grip and muzzle attachments. |
| `lux_weapon_{pistol,shotgun,minigun}*.obj` | Original beveled meshes authored in `Tools/Art/build_arsenal.py`. | Three distinct weapon models with existing grip and barrel attachment axes. |
| `track_maintenance.obj`, `track_streetlamp.obj` | Original meshes authored in `Tools/Art/build_street_dressing.py`. | Joined roadside details using the shared track atlas. |
| `combat_*.obj`, `CombatAtlas.png`, `CombatAtlas_normal.png`, `CombatAtlas_surface.png` | Original medical hardcase, fragmentation grenade, white quadcopter, rotors and shared material maps authored in `Tools/Art/build_combat_props.py`. | In-game field kit with its own 512×512 material atlas. |
| `Assets/Resources/UI/kit_{medkit,grenade,drone}.png` | Blender renders of those original shipped meshes, produced by `Tools/Art/render_fieldkit.py`. | Transparent item illustrations shared by the HUD and upgrades menu. |
| `Assets/Resources/Audio/{Menu,Run,Blast}.ogg`, `{Bite,Claw,AcidHit,Spit}.ogg` | Original score and synthesized effects composed in `Tools/Art/build_audio.py` and `build_damage_audio.py`. | Two looping music cues, explosion and four damage/attack sounds. |
| `Assets/Resources/Audio/{Pistol,Rifle,Shotgun,Minigun}{,_B,_C}.ogg`, `Assets/Resources/Audio/Drone.ogg`, `Tools/Art/SourceAudio/Firearms/*.flac` | Adapted recordings from [The Free Firearm Sound Library](https://opengameart.org/content/the-free-firearm-sound-library) by Ben Jaszczak, Brian Nelson, Kevin Heras and Matthew Nanney, [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/). [Pinned mirror](https://github.com/buddingmonkey/FreeFirearmsSFXLibrary/tree/beb2f4041f3d6740fa0aeaf0e71159bd65a78c1b). | Cropped, mixed to mono, resampled, gain/envelope/reflection edited by `Tools/Art/build_weapon_audio.py`. B/C are subtle offline edits of the same source event, rotated during firing; they are not independent recordings. Minigun is designed from a PPSh report; it is not a recorded rotary gun. Exact source paths, authors, crops and SHA-256 are in [PROVENANCE.json](Tools/Art/SourceAudio/Firearms/PROVENANCE.json); [full CC0 text](Tools/Art/SourceAudio/Firearms/CC0-1.0.txt) and lossless excerpts are bundled for offline rebuilding. |
| `Assets/Resources/UI/Arsenal/{pistol,rifle,shotgun,minigun}.png` | Original Blender studio portraits authored in `Tools/Art/render_arsenal_cards.py`. | Separate inventory illustrations with shaped display geometry and materials. The four accepted `Artwork/Weapons` PNGs remain intact and are still used by the HUD. Display-only fittings are not claimed as changes to combat weapon meshes. |
| `combat_muzzle.obj` | Original tapered crossed flash mesh authored in `Tools/Art/build_muzzle_flash.py`. | Small alpha-textured muzzle flash replacing the former solid sphere/box on bundled heroes. |
| `docs/design/*-blender.jpg`, `docs/design/*-blender.gif` | Blender renders of the shipped meshes and textures. | Character, motion, and portrait composition reviews. |
| `docs/design/field-kit-hud-layout.jpg`, `docs/design/field-kit-hud-strip.png` | Reconstruction of managed UI layout using the game's own artwork, produced by `Tools/Art/preview_interface.py`. | Layout review only; not a Unity screenshot. |
| `docs/design/arsenal-milestones-layout.jpg` | Reconstruction of managed UI layout with the four accepted weapon images, produced by `Tools/Art/preview_interface.py`. | Arsenal unlock review only; not a Unity screenshot. |

The existing Polyfork license and source notes in the repository continue to apply to their listed external assets.

## December 12 design pass

| Files | Origin | Usage |
| --- | --- | --- |
| `Tools/Art/Survival*.svg` and `Assets/Resources/UI/Survival*.png` | Original hand-authored vector paths for the game, exported with Inkscape. | Logo, section plates and gameplay HUD. No external font file or stock image in these four graphics. |
| Backpack fittings, shoulder harness, padding and belt lining in `Max.fbx` and `Eva.fbx` | Original project meshes from `Tools/Art/build_pack_gear.py` and `tactical_wardrobe.py`. Original procedural canvas, webbing and vertex occlusion use the existing character atlas and skeleton. | Includes the Blender previews in `docs/design/harness-*`. |
| `ZSRInfectedRelief`, bridge markers, lookout towers and gate effects | Original procedural geometry and shader code for the project. | Uses existing project textures. Shader includes and six Lit material references resolve through the project's Unity packages. |
| `docs/design/dec12-*-blender.jpg` | Blender inspection renders using the project's meshes, textures and test lighting. | Comparison evidence only. |
| `docs/design/dec12-{menu,hud}-layout.jpg` | Reconstructed from UI probe output, the existing menu font and game assets with `Tools/Art/preview_interface.py`. | Layout evidence only. |

The follow-up motion and performance pass uses project-authored pack flaps, straps, buckle geometry and bridge details with the existing atlases. The original equipment is now integrated in the survivor FBX models. The two `docs/design/dec12-motion-*-blender.jpg` comparisons use those assets with Blender inspection lighting. No new external art assets were added.

The close-range Armored harness and shoulder shells, the torn Runner jacket, the bridge lens and reflection geometry are original code-generated additions. They reuse the existing character and road atlases. The comparison in `docs/design/dec12-armored-runner-blender.jpg` renders the shipped FBXs with and without the additions in Blender. No new external assets are required.

### Значок брони и материалы проверки
`Assets/Resources/UI/kit_armor.png` создан в Blender из геометрии жилета проекта и оригинальных деталей разгрузки. Скрипт — `Tools/Art/render_armor_card.py`. Превью `docs/design/refined-*.jpg` используют интерфейс и модели этого проекта. Новых сторонних материалов нет.

### Пряди, одежда и лица заражённых
Обновлённые FBX и карты CharacterAtlas используют те же исходники MakeHuman CC0, указанные выше. Дополнительные пряди, надбровные дуги, скулы, выкройки, отделка и карты затенения созданы в проекте. Снимки `docs/design/field-*` получены из игровых моделей и материалов в Blender, без сторонних изображений.

### Крепления, ткань, лестницы и покрытие моста
Девять обновлённых FBX сохраняют исходную базу MakeHuman CC0. Шнуровка, скатка, детали одежды, наружные лестницы, металл ограждений и карты дорожного покрытия созданы скриптами проекта в Tools/Art. Иллюстрации `docs/design/crossing-*` получены в Blender с использованием ассетов проекта. Новых сторонних материалов нет.

## Убежище и мастерская

- Для этой версии с помощью OpenAI Image Generation созданы оригинальные изображения укреплённой квартиры и двух вымышленных персонажей. В проект включены JPEG-файлы `Assets/Resources/UI/loft.jpg` и `crew.jpg`.
- Геометрия `Meshes/mod_0…7.obj`, `Meshes/relic_Max.obj`, `Meshes/relic_Eva.obj` и миниатюры `UI/mod_0…7.png` создаются скриптом `Tools/Art/build_workshop.py`. Новые части снаряжения используют существующий CharacterAtlas. Дополнительные детали одежды заражённых формирует `ZSRInfectedRelief.cs`.
- Наборы слоёв для примерки оружия `UI/bench_*.png` отрендерены в Blender по штатным мешам lux_weapon и новым модулям. Каждый из четырёх атласов содержит девять ячеек. Превью в отчёте используют только ресурсы проекта и тестовые данные.

## Складки одежды и рельеф предплечий

Девять моделей в `Assets/Resources/ProductionArt` пересобраны из прежних исходников MakeHuman CC0 и материалов проекта. Форму воротников и рукавов Макса и Евы, пластину на руке бронированного и рельеф тканей остальных заражённых создают скрипты в `Tools/Art`. Новых сторонних моделей, текстур и звуков в этой правке нет.

## Иллюстрации режимов и полевого журнала

- `Assets/Resources/UI/routes.png` содержит восемь сюжетных иллюстраций для выбора режима.
- `Assets/Resources/UI/bestiary.png` содержит портреты для бестиария. Используются ячейки 1–6 и 8–17.
- `Assets/Resources/UI/bosses.png` содержит четыре оригинальных портрета сюжетных боссов.
- Все три атласа созданы для Zombie Survival Run с помощью OpenAI Image Generation. Сторонние игровые ассеты и фотографии людей для них не загружались. Предпросмотры в `docs/audit/guide` и `docs/audit/trails` также используют уже включённые в проект изображения и шрифты.

## Перевод интерфейса и кампании

- В `Assets/Resources/Languages/*.txt` лежат переводы текстов из исходников игры. Для черновиков использовались локальные модели [Argos Translate](https://github.com/argosopentech/argospm-index) через CTranslate2. Версии ru→en 1.9, en→es 1.0, en→pt 1.9, en→fr 1.9, en→de 1.3. Модели и программы перевода в игру не включены. Названия глав, районов, основные кнопки и предупреждения отредактированы вручную. Полной языковой вычитки ещё не было.
- Пять атласов `Gates_*.png` нарисованы генератором `Tools/Art/build_track_props.py` на основе существующей сетки ворот и шрифта DejaVu Sans Condensed Bold. [Лицензия шрифта DejaVu](https://dejavu-fonts.github.io/License.html).

## Android advertising

The Gradle export step resolves [Yandex Mobile Ads 7.18.8](https://central.sonatype.com/artifact/com.yandex.android/mobileads/7.18.8) from Maven Central. Use is subject to [Yandex Advertising Network terms](https://legal.yandex.com/partner_ch/). This repository includes the project's Java bridge and no third-party AAR. Review the resolved SDK and transitive dependencies before distribution.
