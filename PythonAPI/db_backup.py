import subprocess
import json
import os
from datetime import datetime
from pathlib import Path
import logging
import sys

# Create logs directory with better error handling
def setup_logging():
    """Setup logging directory and configuration"""
    try:
        log_dir = Path(__file__).parent.parent / "Backups" / "Logs"
        log_dir.mkdir(parents=True, exist_ok=True)
        
        logging.basicConfig(
            filename=log_dir / f"db_backup_{datetime.now().strftime('%Y-%m-%d')}.log",
            level=logging.INFO,
            format="%(asctime)s - %(levelname)s - %(message)s"
        )
        return True
    except Exception as e:
        print(f"Error setting up logging: {str(e)}")
        return False

setup_logging()

def load_connection_string():
    """ Load connection string from appsettings.json"""
    try:
        # Look for appsettings.json in multiple locations
        config_paths = [
            Path(__file__).parent.parent / "appsettings.json",  # Project root
            Path(__file__).parent / "appsettings.json",  # PythonAPI folder
        ]
        
        for config_path in config_paths:
            if config_path.exists():
                with open(config_path, "r") as f:
                    config = json.load(f)
                    conn_string = config.get("ConnectionStrings", {}).get("DefaultConnection")
                    if conn_string:
                        logging.info(f"Connection string loaded from {config_path}")
                        return conn_string
        
        logging.error("Connection string not found in any appsettings.json")
        return None
        
    except Exception as e:
        logging.error(f"Error loading connection string: {str(e)}")
        return None

def parse_connection_string(con_string):
    """Parse MySQL connection string"""
    parts = {}
    for item in con_string.split(';'):
        if '=' in item:
            key, value = item.split('=', 1)
            parts[key.strip()] = value.strip()
    return parts

def backup_database(db_config):
    """ Execute database backup using mysqldump"""
    try:
        backup_dir = Path(__file__).parent.parent / "Backups" / "data"
        backup_dir.mkdir(parents=True, exist_ok=True)
        
        timestamp = datetime.now().strftime('%Y%m%d_%H%M%S')
        backup_file = backup_dir / f"printtrackdb_backup_{timestamp}.sql"
        
        # Build mysqldump command
        cmd = [
            "mysqldump",
            f"--user={db_config.get('User', 'root')}",
            f"--password={db_config.get('Password')}",
            f"--host={db_config.get('Server', 'localhost')}",
            f"--port={db_config.get('port', '3306')}",
            "--single-transaction",
            "--quick",
            "--lock-tables=false",
            db_config.get('Database', 'printtrackdb'),
            f"> {backup_file}"
        ]
        
        # Execute backup
        result = subprocess.run(" ".join(cmd), shell=True, capture_output=True, text=True)
        
        if result.returncode != 0:
            error_msg = result.stderr or "Unknown error"
            logging.error(f"Backup failed: {error_msg}")
            return {"success": False, "error": error_msg}
        
        # Verify file was created
        if backup_file.exists():
            file_size_mb = backup_file.stat().st_size / (1024 * 1024)
            logging.info(f"Database backup successful!")
            logging.info(f"   File: {backup_file}")
            logging.info(f"   Size: {file_size_mb:.2f} MB")
            return {"success": True, "file": str(backup_file), "timestamp": timestamp}
        else:
            logging.error("Backup file was not created")
            return {"success": False, "error": "Backup file not created"}
        
    except FileNotFoundError:
        error_msg = "mysqldump not found in PATH. Please install MySQL Server with tools."
        logging.error(f"Error: {error_msg}")
        return {"success": False, "error": error_msg}
    except subprocess.CalledProcessError as e:
        logging.error(f" Backup failed: {str(e)}")
        return {"success": False, "error": str(e)}
    except Exception as e:
        logging.error(f" Unexpected error during backup: {str(e)}")
        return {"success": False, "error": str(e)}

def cleanup_old_backups(days_to_keep=30):
    """Remove backups older than specified days"""
    try:
        backup_dir = Path(__file__).parent.parent / "Backups" / "data"
        
        if not backup_dir.exists():
            return 0
        
        cutoff_time = datetime.now().timestamp() - (days_to_keep * 86400)
        
        deleted_count = 0
        for backup_file in backup_dir.glob("*.sql"):
            if os.path.getctime(backup_file) < cutoff_time:
                try:
                    backup_file.unlink()
                    deleted_count += 1
                    logging.info(f"Deleted old backup: {backup_file.name}")
                except Exception as e:
                    logging.warning(f"Could not delete {backup_file.name}: {str(e)}")
        
        if deleted_count > 0:
            logging.info(f"Cleanup complete: {deleted_count} old backups removed")
        
        return deleted_count
    except Exception as e:
        logging.error(f"Cleanup failed: {str(e)}")
        return 0

def main():
    """Main backup orchestration"""
    logging.info("=" * 50)
    logging.info("Database Backup Started")
    logging.info("=" * 50)
    
    try:
        # Load connection string from appsettings.json
        conn_string = load_connection_string()
        
        if not conn_string:
            logging.error("Connection string not configured")
            return {"success": False, "error": "Connection string not configured in appsettings.json"}
        
        # Parse connection details
        db_config = parse_connection_string(conn_string)
        
        # Validate required fields
        if not db_config.get('Database'):
            logging.error("Database name not specified in connection string")
            return {"success": False, "error": "Database name not specified"}
        
        # Execute backup
        result = backup_database(db_config)
        
        if result["success"]:
            # Cleanup old backups
            cleanup_old_backups(days_to_keep=30)
        
        logging.info("=" * 50)
        logging.info("Database Backup Completed")
        logging.info("=" * 50)
        return result
        
    except Exception as e:
        logging.error(f"Fatal error: {str(e)}")
        return {"success": False, "error": str(e)}

if __name__ == "__main__":
    result = main()
    print(json.dumps(result))
    sys.exit(0 if result.get("success") else 1)