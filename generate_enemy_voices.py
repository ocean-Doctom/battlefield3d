"""Batch-synthesize enemy tactical radio lines with edge-tts.

Run from the folder where EnemyVoices/ should appear:

    pip install edge-tts
    python generate_enemy_voices.py

Voice: zh-CN-YunjianNeural, rate +10%.
"""

import asyncio
from pathlib import Path

import edge_tts

VOICE = "zh-CN-YunjianNeural"
RATE = "+10%"

LINES = {
    "spot_01": "发现目标！两点钟方向！",
    "spot_02": "有动静，是敌人！开火！",
    "spot_03": "盯住那个窗口，别让他跑了！",
    "combat_01": "火力压制！压住他！",
    "combat_02": "掩护我，向前推进！",
    "combat_03": "别露头，在掩体后面！",
    "reload_01": "弹匣打空了，掩护我！",
    "reload_02": "换弹夹！盯紧点！",
    "grenade_01": "吃颗手雷吧！",
    "grenade_02": "呼叫火力覆盖，注意规避！",
    "hurt_01": "呃！我中弹了！",
    "hurt_02": "该死，护甲被打穿了！",
    "hurt_03": "需要支援，我受伤了！",
    "search_01": "人呢？仔细搜搜周围房间。",
    "search_02": "保持警惕，他肯定还在这片建筑里。",
    "search_03": "注意侧翼，别被偷袭了。",
}


async def synthesize(out_dir: Path) -> None:
    out_dir.mkdir(parents=True, exist_ok=True)
    for name, text in LINES.items():
        dest = out_dir / f"{name}.mp3"
        communicate = edge_tts.Communicate(text, VOICE, rate=RATE)
        await communicate.save(str(dest))
        print(dest)


def main() -> None:
    asyncio.run(synthesize(Path("EnemyVoices")))


if __name__ == "__main__":
    main()
