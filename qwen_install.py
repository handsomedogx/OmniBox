"""Run with uv run --no-project --python 3.12 qwen_install.py."""
import hashlib
import os
from pathlib import Path
import shutil
import subprocess
import sys
import urllib.request

FILES = {
  "tokenizer_config.json": "4942d005604266809309cabc9f4e9cb89ce855d59b14681fdc0e1cc62ea26c4c",
  "generation_config.json": "1da527824d81e07118facff437e03f2e24a23311e3bdeb2368973fe77e5f275c",
  "preprocessor_config.json": "45e120a4eda2c20c5d7f2ea9354e63536bf35e27aa573fb7cdf78017b378770d",
  "merges.txt": "8831e4f1a044471340f7c0a83d7bd71306a5b867e95fd870f74d0c5308a904d5",
  "configuration.json": "c57f6a580d63f7465c6a22ba95847aee05a1ae1181f5abddffb943d9febda061",
  "vocab.json": "ca10d7e9fb3ed18575dd1e277a2579c16d108e32f27439684afa0e10b1440910",
  "model-00001-of-00002.safetensors": "a4cd1f1a04d90b757dc7f7dd26254e69a013b19e80efe590a83c6a3bde8608d6",
  "model-00002-of-00002.safetensors": "6e0b9d9e09e2e0238e7ef3cc8a484ab387e91b90f1900bedf88bc92d7929ccfc",
  "chat_template.json": "75a8cfca24f00de72d796fbfed6858fc9614ef3dabd8696684cc3bc03a9c58ff",
  "config.json": "2e74a751548b8ad7d7526d29365ad8144c345d8b412b1152d25dc6698452712f",
  "model.safetensors.index.json": "f994739fe38e5210b9e3e8ce6c6307315e2ceac3cb630e7b7414d69dce520f60"
}


def digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def install():
    os.environ['UV_HTTP_TIMEOUT'] = '600'
    ai = Path(os.environ['LOCALAPPDATA']) / 'OmniBox' / 'ai'
    runtime = ai / 'runtime'
    python = runtime / 'Scripts' / 'python.exe'
    uv = shutil.which('uv') or str(Path.home() / '.local/bin/uv.exe')
    ai.mkdir(parents=True, exist_ok=True)
    if not python.exists():
        subprocess.run([uv, 'venv', '--python', '3.12', str(runtime)], check=True)
    pip = [uv, 'pip', 'install', '--python', str(python)]
    subprocess.run(pip + ['torch==2.8.0+cu128', 'torchaudio==2.8.0+cu128', '--default-index', 'https://download.pytorch.org/whl/cu128', '--native-tls', '--no-deps'], check=True)
    subprocess.run(pip + ['qwen-asr==0.0.6', 'torch==2.8.0', 'torchaudio==2.8.0', '--native-tls'], check=True)
    subprocess.run([str(python), '-I', '-c', 'from qwen_asr import Qwen3ASRModel'], check=True)
    if '--runtime-only' in sys.argv:
        return
    directory = ai / 'Qwen3-ASR-1.7B'
    directory.mkdir(exist_ok=True)
    for name, expected in FILES.items():
        path = directory / name
        print('Checking', name, flush=True)
        if path.exists():
            if digest(path) == expected:
                continue
            raise ValueError(f'Checksum mismatch: {path}. Move the existing file before retrying.')
        temp = directory / (name + '.part')
        with urllib.request.urlopen('https://modelscope.cn/models/Qwen/Qwen3-ASR-1.7B/resolve/master/' + name, timeout=120) as response, temp.open('wb') as out:
            shutil.copyfileobj(response, out, length=1024 * 1024)
        if digest(temp) != expected:
            raise ValueError(f'Checksum mismatch: {temp}')
        temp.rename(path)


if __name__ == '__main__':
    install()
