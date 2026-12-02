using UnityEngine;
using UnityEngine.SceneManagement;

public class PlayerAnimTrigger : MonoBehaviour
{
    Player player;
    PlayerStatus status;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        player = GetComponentInParent<Player>();
        status = GetComponentInParent<PlayerStatus>();
    }
    public void SetInvincibleTrue()   //무적 적용
    {
        status.SetInvincible(true);
    }
    public void SetInvincibleFalse()   //무적 해제
    {
        status.SetInvincible(false);
    }

    public void DeathSound()   //사망 사운드 재생
    {
        AudioManager.instance.PlaySFX(AudioManager.SFX.Death);
    }

    public void ReStart()
    {
        if (GameManager.instance != null)
        {
            Player.instance.SpriteOrder(300);
            if (SaveManager.IsInBossFight)
            {
                SaveManager.ContinueFromSave(restoreFullHp: true);
            }
            else
            {
                GameManager.instance.LoadScene(SceneManager.GetActiveScene().name, skipFadeOut: true);
            }
        }
    }
    public void SpawnParticle(string key)   //파티클 생성
    {
        GameObject particle = ParticleManager.Instance.Get(key, transform.position, Quaternion.identity);
        
        if(key == "Player_Walk")
            particle.transform.position = transform.position - new Vector3(0, 0.5f, 0);

    }

    public void JumpUpdateInAnimTrigger()   //점프 애니메이션 업데이트
    {
        player.JumpAnimUpdate(true);
    }

}
