"""Local OmniBox worker. Arguments: model directory, mono 16 kHz WAV, language, TXT."""
import json
import os
import sys
from pathlib import Path

os.environ.update(HF_HUB_OFFLINE='1', TRANSFORMERS_OFFLINE='1', HF_HUB_DISABLE_TELEMETRY='1')


def progress(stage, fraction=None, detail=''):
    print('OMNIBOX_PROGRESS ' + json.dumps(dict(stage=stage, fraction=fraction, detail=detail), ensure_ascii=False), flush=True)


def blocks(audio):
    # Keep long recordings bounded and cut at the quietest 100 ms near each boundary.
    import numpy as np
    rate = 16000
    if audio.samplerate != rate or audio.channels != 1:
        raise ValueError('需要 16 kHz 单声道 WAV')
    while audio.tell() < len(audio):
        samples = audio.read(rate * 100, dtype='float32')
        if audio.tell() < len(audio):
            tail = samples[-10 * rate:].reshape(100, rate // 10)
            quiet = int(np.argmin(np.mean(tail ** 2, axis=1)))
            cut = 90 * rate + quiet * (rate // 10) + rate // 20
            audio.seek(cut - len(samples), 1)
            samples = samples[:cut]
        if len(samples) and np.any(samples):
            yield samples, rate


def transcribe(folder, source, lang, target):
    progress('启动 Qwen 运行环境')
    import torch
    import soundfile as sf
    from qwen_asr import Qwen3ASRModel
    language = {'zh': 'Chinese', 'auto': None, 'ja': 'Japanese', 'en': 'English'}[lang]
    gpu = torch.cuda.is_available()
    dtype = (torch.bfloat16 if torch.cuda.is_bf16_supported() else torch.float16) if gpu else torch.float32
    device = torch.cuda.get_device_name(0) if gpu else 'CPU'
    progress('加载 Qwen 模型', detail=device)
    model = Qwen3ASRModel.from_pretrained(
        str(Path(folder).resolve(strict=True)), device_map='cuda:0' if gpu else 'cpu',
        dtype=dtype, local_files_only=True, max_inference_batch_size=1, max_new_tokens=2048)
    written = False
    with sf.SoundFile(source) as audio, open(target, 'x', encoding='utf-8-sig') as out:
        progress('语音识别', 0, device)
        for index, block in enumerate(blocks(audio), 1):
            text = model.transcribe(audio=block, language=language)[0].text.strip()
            if text:
                print(text, file=out)
                written = True
            progress('语音识别', audio.tell() / len(audio), f'{device} · 已完成 {index} 段 · {audio.tell() / 16000:.0f} / {len(audio) / 16000:.0f} 秒')
    if not written:
        raise ValueError('没有识别到语音')


if __name__ == '__main__':
    try:
        transcribe(*sys.argv[1:])
    except Exception as exc:
        print(f'{type(exc).__name__}: {exc}', file=sys.stderr)
        sys.exit(1)
