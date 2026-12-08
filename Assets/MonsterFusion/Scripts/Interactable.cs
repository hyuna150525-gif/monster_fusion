using UnityEngine;
using UnityEngine.InputSystem;

namespace MonsterFusion
{
    public enum Station { Order, Fusion, Release, Archive, Possess, Online }

    /// <summary>A lab station the player can use with E.</summary>
    public class Interactable : MonoBehaviour
    {
        public Station station;
        public float radius = 2.4f;

        void Awake()
        {
            // the fusion console's anchor sits behind its deep desk and floor pipes block the front:
            // reach it from anywhere along the front edge
            if (station == Station.Fusion) radius = Mathf.Max(radius, 3.3f);
        }

        public string Prompt => station switch
        {
            Station.Order => "[E] 몬스터 주문 단말기",
            Station.Fusion => "[E] 유전자 합성 콘솔",
            Station.Release => "[E] 출격 게이트 — 출격 / 판매",
            Station.Archive => "[E] 유전자 도감",
            Station.Possess => "[E] 빙의 기계 — 몬스터 조종 테스트",
            Station.Online => "[E] 온라인 통신기",
            _ => "[E] 사용"
        };
    }
}
