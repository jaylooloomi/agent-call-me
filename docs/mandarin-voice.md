# 免費、低延遲中文語音

- 輸入：[SpeakSlow](https://github.com/Jeffrey0117/SpeakSlow) 是本機聽寫，不是發聲；先比它用的 sherpa-onnx 串流 Zipformer 與輕量 Paraformer。作者的停止錄音後貼上速度不是電話來回延遲。
- 輸出：[Piper 華燕 x_low](https://huggingface.co/rhasspy/piper-voices/tree/main/zh/zh_CN/huayan) 先作 CPU 基準，[Kokoro INT8](https://k2-fsa.github.io/sherpa/onnx/tts/pretrained_models/kokoro.html) 比中英混讀，[MOSS-TTS-Nano ONNX](https://github.com/OpenMOSS/MOSS-TTS-Nano#onnx-cpu-inference) 比串流首聲。未測不能稱最快。
- 用公開或合成音訊測「明天十點」「先不要合併」等數字、否定及中英專名，記錄首字、句尾定稿、首個可聽聲音、冷／暖機；音訊和模型都在測試機，不接付費 API。
- 雲端初試：未能安裝 Piper，模型下載逾時，未拿到速度數據；無登入、撥號或錄音。
