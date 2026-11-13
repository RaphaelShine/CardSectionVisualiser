// ( ) 안의 장면 이름. 값이 CardSprites의 장면 번호가 된다
// 이름은 Masses/Cards/곡/ 안의 Sprite 파일 이름과 같아야 한다
// 새 Sprite를 넣으면 여기에도 추가한다
public enum CardName
{
    // LookOutTheWindow
    창문,
    눈창문,
    밤창문,
    눈밤창문,
    썰매,
    밤,
    트리,
    성탄빛,
    별들과구유,
    눈싸움,
    눈안싸움,
    밤썰매,
    밤거리,
    즐겁게,
    사라지기,
    노을얼굴,
    // NewMiracle
    꽃봉오리,
    접기,
    주님말씀,
    하늘,
    꽃여러개,
    신랑신부,
    술통,
    마리아예수,
    아직,
    그러나,
    포도주,
    고민,
    왕관,
    예수님,
    판단,
    하트,
    기도손,
    애들얼굴,
}

// { } 안의 Command 이름. 텍스트의 띄어쓰기는 무시한다. 예) {격자로 점멸} -> 격자로점멸
// 텍스트에 새 Command 이름을 쓰면 여기에도 추가한다
public enum CommandType
{
    None,               // {} 또는 { } 생략
    격자로점멸,
    첫줄,
    둘쨋줄,
    셋쨋줄,
    둘쨋줄셋쨋줄,
    윗줄부터한줄씩펼친다,
    윗줄부터한줄씩천천히펼친다,
    윗줄부터한줄씩빠르게펼친다,
    카드박수,
    셋쨋줄가사,
    둘쨋줄가사,
    밑에서위로펼친다,
    밑에서위로천천히펼친다,
    밑에서위로빠르게펼친다,
    두박에,
    카드전체쫘라락넘기기,
    수어,
    꺾기,
    인사,
}

// 프롬프트 텍스트파일의 한 줄
// (장면/장면) [가사] {Command}
public class Prompt
{
    public int lineNumber;  // 텍스트파일에서의 줄 번호(1부터). 에러 메시지용
    public int beat;        // 이 줄이 실행되는 박
    public int[] cardNums;  // ( ) 안의 장면들을 CardName으로 바꾼 값. 예) (창문/눈) -> {0, 1}, () -> {}
    public string lyric;    // [ ] 안의 가사. 텍스트 그대로
    public int command;     // { } 안의 글을 CommandType으로 바꾼 값

    public override string ToString()
    {
        string[] cardNames = new string[cardNums.Length];
        for (int i = 0; i < cardNums.Length; i++)
            cardNames[i] = ((CardName)cardNums[i]).ToString();

        return $"({string.Join("/", cardNames)}) [{lyric}] {{{(CommandType)command}}}";
    }
}
