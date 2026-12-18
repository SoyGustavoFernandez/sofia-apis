FROM python:3.15.3-slim@sha256:b70a7fb3e60ceaf202ec9643be7d05cfddd334840ec58c54cda64242d743e41d

WORKDIR /app

RUN pip install --upgrade pip

COPY requirements.txt requirements-model.txt ./
RUN pip install --no-cache-dir -r requirements.txt

# Model wheel is verified by hash; its dependencies (spaCy) come from requirements.txt
RUN pip install --no-cache-dir --no-deps --require-hashes -r requirements-model.txt

COPY main.py .

RUN useradd --uid 10001 --no-create-home --shell /usr/sbin/nologin presidio
USER 10001

EXPOSE 8000

CMD ["uvicorn", "main:app", "--host", "0.0.0.0", "--port", "8000"]
