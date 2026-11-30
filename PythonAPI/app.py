from ast import In
from ctypes import pythonapi
import datetime
from math import e
import secrets
from unittest import result
from flask import Flask, request, jsonify
from functools import wraps
from flask_cors import CORS
import pandas as pd
from prophet import Prophet
from db_backup import main as backup_database
from dotenv import load_dotenv #type: ignore
import os
import jwt # type: ignore


load_dotenv()  # Load environment variables from .env file

app = Flask(__name__)
CORS(app)

SECRET_KEY = os.getenv('JWT_SECRET_KEY', 'default_secret_key')
PYTHON_API_KEY = os.getenv('PYTHON_API_KEY', 'default_secret_key')
FLASK_ENV = os.getenv('FLASK_ENV', 'development')
API_PORT = int(os.getenv('API_PORT', 5000))
API_HOST = os.getenv('API_HOST', '127.0.0.1')

if SECRET_KEY == 'default_secret_key' or PYTHON_API_KEY == 'default_secret_key':
    print("WARNING: Using default keys. Please set JWT_SECRET_KEY and PYTHON_API_KEY in .env file")




def token_required(f):
    @wraps(f)
    def decorated(*args, **kwargs):
        token = None
        if 'Authorization' in request.headers:
            auth_header = request.headers['Authorization']
            try:
                token = auth_header.split(" ")[1]
            except IndexError:
                return jsonify({"error": "Token format is invalid."}), 401

        if not token:
            return jsonify({"error": "Authorization Token is missing!"}), 401

        try:
            payload = jwt.decode(token, SECRET_KEY, algorithms=["HS256"])
            request.user = payload
        except jwt.ExpiredSignatureError:
            return jsonify({"error": "Token has expired!"}), 401
        except jwt.InvalidTokenError:
            return jsonify({"error": "Token is invalid!"}), 401

        return f(*args, **kwargs)

    return decorated

@app.route('/health', methods=['GET'])
def health_check():
    return jsonify({"status": "API is running", "timestamp": datetime.datetime.utcnow().isoformat()}), 200


@app.route('/auth/token', methods=['POST'])
def generate_token():
    try:
        data=request.get_json()
        
        if not data or 'api_key' not in data:
            return jsonify({"error": "API key is required in request body."}), 400

        if data['api_key'] != PYTHON_API_KEY:
            return jsonify({"error": "Invalid API key."}), 401


        payload = {
        'iat': datetime.datetime.utcnow(),
        'exp': datetime.datetime.utcnow() + datetime.timedelta(hours=24),
        'purpose': 'forecast_api'
        }

        token = jwt.encode(payload, SECRET_KEY, algorithm='HS256')
        return jsonify({
            "token": token,
            "expires_in": 86400,
            "token_type": "Bearer"
            }), 200
    except Exception as ex:
        print("Token Generation Error:", str(ex))
        return jsonify({"error": "An error occurred while generating the token."}), 500



@app.route('/forecast', methods=['POST'])
@token_required
def forecast():

    try:
        data = request.get_json()

        # Check if data was received
        if not data:
            return jsonify({
                "error": "No input data was received."
            }), 400

        # Convert JSON to DataFrame
        df = pd.DataFrame(data)

        # Check required columns
        if 'ds' not in df.columns or 'y' not in df.columns:
            return jsonify({
                "error": "Input data must contain 'ds' and 'y' columns."
            }), 400

        # Convert data types
        df['ds'] = pd.to_datetime(df['ds'], errors='coerce')
        df['y'] = pd.to_numeric(df['y'], errors='coerce')

        # Remove invalid rows
        df = df.dropna(subset=['ds', 'y'])

        # Sort by date
        df = df.sort_values('ds')

        # Combine duplicate dates if necessary
        df = (
            df.groupby('ds', as_index=False)['y']
            .sum()
        )

        # Minimum data requirement
        if len(df) < 14:
            return jsonify({
                "error": "At least 14 days of historical sales data are required for forecasting."
            }), 400

        # Create Prophet model
        model = Prophet(
            daily_seasonality=False,
            weekly_seasonality=True,
            yearly_seasonality=False
        )

        # Train model
        model.fit(df)

        # Generate next 30 days
        future = model.make_future_dataframe(
            periods=30,
            freq='D'
        )

        # Generate forecast
        forecast = model.predict(future)

        # Get only future 30 days
        result = forecast[
            ['ds', 'yhat', 'yhat_lower', 'yhat_upper']
        ].tail(30)

        # Format date for JSON
        result['ds'] = result['ds'].dt.strftime('%Y-%m-%d')

        # Prevent negative sales predictions
        result['yhat'] = result['yhat'].clip(lower=0)
        result['yhat_lower'] = result['yhat_lower'].clip(lower=0)
        result['yhat_upper'] = result['yhat_upper'].clip(lower=0)

        return jsonify(
            result.to_dict(orient='records')
        )

    except Exception as ex:

        print("Forecast Error:", str(ex))

        return jsonify({
            "error": str(ex)
        }), 500

@app.route('/backup-database', methods=['POST'])
@token_required
def backup_endpoint():
    try:
        result = backup_database()
        status_code = 200 if result.get('success') else 500
        return jsonify(result), status_code
    except Exception as ex:
        import logging
        logging.error("Backup Database Error: %s", str(ex))
        return jsonify({
            "success": False,
            "error": str(ex)
        }), 500


@app.route('/restore-verify', methods=['POST'])
@token_required
def restore_verify_endpoint():
    try:
        data = request.get_json(silent=True) or {}
        sql_file_path = data.get('sql_file_path')
        test_db_name = data.get('test_db_name')
        result = verify_restore_sql(sql_file_path, test_db_name)
        status_code = 200 if result.get('success') else 500
        return jsonify(result), status_code
    except Exception as ex:
        import logging
        logging.error("Restore Verification Error: %s", str(ex))
        return jsonify({
            "success": False,
            "error": str(ex)
        }), 500

if __name__ == '__main__':
    print(f"Starting Flask API on {API_HOST}:{API_PORT}")
    print(f"Environment: {FLASK_ENV}")
    app.run(
        host=API_HOST,
        port=API_PORT,
        debug=(FLASK_ENV == 'development')
    )