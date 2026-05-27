FROM python:3.12-slim

WORKDIR /app

# Install deps first so layer cache is reused on code-only changes.
COPY requirements.txt .
RUN pip install --no-cache-dir -r requirements.txt

COPY . .

ENV PYTHONUNBUFFERED=1
EXPOSE 8000
# Honor $PORT when the host provides one (Railway/Render/Fly), otherwise 8000.
CMD ["sh", "-c", "uvicorn main:app --host 0.0.0.0 --port ${PORT:-8000}"]
