# CardSectionVisualiser
Unity 6000.6.2f1 (URP). 노래 박자에 맞춰 Child 9명(3행×3열)이 카드섹션을 하는 시각화 프로그램. 전체 구조와 Command 표는 README.md 참고.

## 흐름
곡 선택 → PromptManager가 `Masses/Prompts/<곡>.txt` 읽기 → DivisionManager가 `Masses/Cards/<곡>/` 이미지를 3×3으로 분할, SummonManager가 Child 소환 → Metronome이 노래 재생 위치로 박을 세어 `OnBeat` → GameManager.OnScene이 그 박의 Prompt를 Command로 바꿔 CommandManager로 실행 → ChildBehavior.OpenCard가 자기 조각을 Card 메쉬에 그림.

## 규칙
- 프롬프트 한 줄 = 한 박: `(장면/장면) [가사] {Command}`. 빈 `()`는 카드 유지, `(접기)`는 카드 숨김.
- 장면 이름 = `CardName` enum = 카드 이미지 파일 이름(NFC로 비교). 새 이미지는 enum에도 추가.
- 새 Command: `Prompt.cs`의 `CommandType`에 이름 추가(띄어쓰기 무시) → `Command.cs`에 클래스 → `PromptManager.CreateCommand`의 switch에 연결.
- 박 단위 대기는 `Metronome.Beat2Second` + `manager.StartCoroutine`(CommandManager). `new MonoBehaviour()` 금지.
- 격자 좌표: ChildBehavior.Row/Column은 0부터, 위·왼쪽 기준. Command.row는 0=전체, 1=윗줄…3=아랫줄 / col은 0=전체, 1=오른쪽 끝 열.
- Child는 +z를 향함 → 관객 기준 오른쪽은 -x. 줄별 자세: 서기(CardFace)/무릎(Kneel)/앉기(LongSit).
- Animator 레이어(순서 = ChildBehavior의 레이어 번호): Body(Pose_*), Card(Card_Pose_*), Attention(팔만 차렷, `(접기)` 동안 Weight 1), UpperBody(박수·꺾기). 없는 상태는 PlayState가 건너뜀.
- 에셋 로드는 Addressables(카드는 label, CardChild는 AssetReference).
- 화면 꾸밈은 `StageLook`(씬에 없음, `RuntimeInitializeOnLoadMethod`로 Main Camera에 붙음)이 실행 중에만 적용: 배경은 Screen Space - Camera 캔버스, 색은 MaterialPropertyBlock, 카메라는 Child 무리 bounds와 `UIManager.PanelScreenFraction`으로 구도를 잡음. UI 그림(둥근 모서리 등)은 UIManager가 텍스처를 만들어 씀.

## Blender 작업 (BlenderMCP)
- 모델: bmesh로 만든 단순 메시, 키 = 카드 세로×3(현재 1.715m, 6세 비율을 그대로 확대), 팔다리는 관절마다 끊기지 않는 관. 웨이트는 자동 대신 관절 경계 smoothstep 블렌드로 직접 지정. 크기 변경 후 transform_apply로 scale 1 유지.
- 리그 `Child_Rig`: 몸통 체인 + 팔다리 FK, 손발은 IK(`IK_hand/IK_foot` + pole). 팔 IK는 `rig["arm_ik"]`(드라이버)로 켜고 끔. 아이는 -Y 정면, 아이 기준 왼쪽 = +X.
- 포즈 `Pose_*`/`Card_Pose_*`: 1프레임 액션. hips를 내리고 IK_foot으로 다리 배치, 카드 중심은 얼굴 높이(서기 1.556m − hips 하강량). 키를 바꿀 땐 리그를 transform_apply하고 Pose_*·Card_Pose_*의 location 키만 같은 배율로 곱함(회전 키와 UpperBody_* 클립은 그대로), 손은 카드 좌우 끝을 잡음.
- 상체 클립(`UpperBody_Clap/Bend`): IK로 자세를 잡은 뒤 상체 뼈 로컬 회전만 FK로 베이크(hips·다리 키 없음, arm_ik=0) → 다리 자세와 무관. NLA로 Pose_* 위에 REPLACE로 겹쳐 검증.
- 차렷(`UpperBody_Attention`): 1프레임, 팔 뼈 FK 회전만(upper_arm을 아래로, 몸에서 7도 벌림). Unity에서는 팔만 덮는 Attention 레이어로 세 자세에 공통으로 씀.
- 꺾기(`UpperBody_Bend`)의 팔: 1프레임은 카드를 든 팔, 13프레임까지 손(IK_hand)을 차렷 위치로 직선 이동시켜 푼 팔을 FK로 매 프레임 베이크, 26·40프레임은 차렷 값 → 끝나면 Attention 레이어와 같은 자세. 몸통 키(1·14·26·40)는 그대로.
- FBX 내보내기: Bake Animation + Only Deform Bones, object_types는 ARMATURE·MESH, 나머지는 기본값(`Assets/Masses/Models/CardChild.fbx`에 덮어씀).

## 작업 시 주의
- Unity 에디터가 열려 있으므로 `.unity`/`.asset` 파일을 직접 고치지 말고 코드나 Inspector 안내로 해결.
- 여기서는 Unity로 컴파일할 수 없음. 파서·enum 등은 scratchpad의 dotnet 프로젝트로 검증하고, 미검증이면 그렇게 보고.
- 주석과 답변은 한국어, 기존 코드 스타일(짧은 한국어 주석)을 따른다.

## 겪은 버그와 수정
- CardChild 포즈가 안 먹음: Blender 1프레임 take를 Unity가 0-0 범위로 잘라 빈 클립이 됨 → `ChildAnimatorBuilder.FixClipRanges`가 0-1로 늘림(FBX 재임포트 시 자동). Controller는 지우지 말고 레이어만 재구성(guid 유지).
- 박수·꺾기 클립은 다리가 고정 자세 → UpperBody 레이어(spine 이하 AvatarMask, Write Defaults 끔, 기본 Weight 0)에서 재생 중에만 Weight 1.
- 재컴파일 뒤 곡 선택이 안 먹음: 에디터가 `GameManager.CurrentSong`(Serializable)을 빈 객체로 채우고, Enter Play Mode Options(도메인·씬 리로드 끔)에서는 그 값이 남음 → `Start`에서 null로 초기화.
- FBX에 새 take를 넣어도 클립이 안 생김: 저장된 clipAnimations가 있으면 새 take가 자동으로 안 들어옴 → `FixClipRanges`가 빠진 take를 더함. 에디터가 뒤에 있으면 delayCall이 늦으니 Tools > Build Child Animator로 바로 실행.
- 상체 동작이 두 번째부터 안 나옴: Play 직후엔 지난 재생의 normalizedTime≥1이 읽혀 바로 꺼짐 → `normalizedTime<1`을 본 뒤에만 종료 판정.
- CardChild.fbx를 새로 넣자 애니메이션이 전부 멈춤: 상태의 motion(fileID)은 그대로인데 Controller의 실행용 클립 목록(`animationClips`)이 0개가 됨 → FBX 임포트마다 `ChildAnimatorBuilder.Build`로 Controller를 다시 채우고, `EnsureBuilt`도 클립 목록이 비면 다시 만듦.
