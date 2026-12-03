namespace SotM2Chinese;
// Only a freshly supplied StringBuilder argument for an exactly bound card label.
// This does not read TMP backing strings, processing arrays, or formatted counters.
internal static class CardTextInputRules {
 internal static bool CanTranslate(string name,bool bound,bool inputField,bool hasCard,int total,int start,int length) =>
  bound && !inputField && hasCard &&
  name is "Body Label" or "Setup Label" or "Advanced Label" or "Advanced Heading Label" or "Keywords Label" &&
  total>=0 && start>=0 && start<=total && length>0 && length<=32768 && length<=total-start;
}
