FROM node:22-bookworm-slim
RUN apt-get update && apt-get install -y --no-install-recommends \
    ca-certificates python3 python3-pil python3-requests tzdata tesseract-ocr tesseract-ocr-kor \
    && rm -rf /var/lib/apt/lists/* \
    && npm install --global firebase-tools@16.0.0
WORKDIR /app
COPY --chown=node:node collect.py prepare.py verified.json firebase.json ./
COPY --chown=node:node site/index.html site/release.json site/GasanLunch-Windows.zip ./site/
COPY ops/run-cloud.sh ./run-cloud.sh
RUN chown node:node /app
USER node
ENV OMP_THREAD_LIMIT=1 CI=true
CMD ["sh", "run-cloud.sh"]
